using System.Text.Json;
using System.Text.Json.Serialization;

// Uso: dotnet run            -> http://localhost:8770       (iRacing)
//                               http://localhost:8770/config  (configuración)
//                               http://localhost:8770/?demo (carrera simulada para colocar la fuente en OBS)
var port = 8770;
const string Repo = "llavesquisw/PitBanner"; // de aquí salen los avisos de versión nueva en /config
var version = typeof(Feed).Assembly.GetName().Version!.ToString(3);
if (OperatingSystem.IsWindows()) Console.Title = "PitBanner";
var fileArg = Array.IndexOf(args, "--file"); // solo para pruebas: lee un volcado en vez de iRacing
var file = fileArg >= 0 ? args[fileArg + 1] : null;

var builder = WebApplication.CreateBuilder();
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.Logging.AddFilter("Microsoft.Extensions.Hosting", LogLevel.None); // el puerto ocupado se explica abajo
builder.WebHost.UseUrls($"http://localhost:{port}");
var app = builder.Build();

var json = new JsonSerializerOptions(JsonSerializerDefaults.Web)
{
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
};
using var iracing = new IRacingReader(file);
var live = new Feed(iracing.Read);
var demo = new Feed(new DemoRace().Read);
var dataArg = Array.IndexOf(args, "--datos"); // solo para pruebas: otra carpeta de configuración
var store = new Store(dataArg >= 0 ? args[dataArg + 1] : null);
static string Page(string name)
{
    using var reader = new StreamReader(typeof(Feed).Assembly.GetManifestResourceStream(name)!);
    return reader.ReadToEnd();
}
var stop = app.Lifetime.ApplicationStopping;

_ = Task.Run(() => live.Loop(stop, log: true));
_ = Task.Run(() => demo.Loop(stop, log: false));

app.MapGet("/", () => Results.Content(Page("overlay.html"), "text/html; charset=utf-8"));
// Solo se atiende a este mismo PC: así una web cualquiera no puede leer ni cambiar la configuración.
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Host.Host is "localhost" or "127.0.0.1") await next();
    else ctx.Response.StatusCode = 403;
});

app.MapGet("/favicon.ico", () => Results.Stream(typeof(Feed).Assembly.GetManifestResourceStream("icono.ico")!, "image/x-icon"));
app.MapGet("/config", () => Results.Content(Page("config.html"), "text/html; charset=utf-8"));
app.MapGet("/canal", (HttpContext ctx) =>
{
    ctx.Response.Headers.CacheControl = "no-store";
    return Results.Json(new { Canal = store.Load(), Logo = store.Custom("logo") != null, Banner = store.Custom("banner") != null,
        Gana = store.Custom("gana") != null, Pierde = store.Custom("pierde") != null }, json);
});
app.MapGet("/version", () => Results.Json(new { Version = version, Repo }, json));
app.MapPut("/canal", (Canal canal) => { store.Save(canal); return Results.NoContent(); });
// Archivos propios del streamer: logo, banner, gana (adelantas) y pierde (te adelantan)
app.MapGet("/archivo/{name}", (string name, HttpContext ctx) =>
{
    ctx.Response.Headers.CacheControl = "no-store";
    var sound = name is "gana" or "pierde";
    if (!ctx.Request.Query.ContainsKey("original") && store.Custom(name) is { } path) return Results.File(path, sound ? "audio/wav" : "image/png");
    return sound ? Results.Stream(typeof(Feed).Assembly.GetManifestResourceStream(name + ".wav")!, "audio/wav") : Results.NotFound();
});
app.MapPut("/archivo/{name}", async (string name, HttpContext ctx) =>
{
    using var ms = new MemoryStream();
    await ctx.Request.Body.CopyToAsync(ms);
    return store.SaveCustom(name, ms.ToArray()) ? Results.NoContent() : Results.BadRequest();
});
app.MapDelete("/archivo/{name}", (string name) => { store.DeleteCustom(name); return Results.NoContent(); });

app.MapGet("/stream", async (HttpContext ctx) =>
{
    var feed = ctx.Request.Query.ContainsKey("demo") ? demo : live;
    using var cts = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted, stop);
    ctx.Response.ContentType = "text/event-stream";
    ctx.Response.Headers.CacheControl = "no-store";
    try
    {
        while (true)
        {
            await ctx.Response.WriteAsync($"data: {JsonSerializer.Serialize(new { Data = feed.Current, V = store.Version.ToString() }, json)}\n\n", cts.Token);
            await ctx.Response.Body.FlushAsync(cts.Token);
            await Task.Delay(200, cts.Token);
        }
    }
    catch (OperationCanceledException) { }
});

Console.WriteLine($"PitBanner {version}");
Console.WriteLine($"Configuración / Settings:  http://localhost:{port}/config");
Console.WriteLine($"URL para OBS / OBS URL:    http://localhost:{port}");
Console.WriteLine("Esperando a iRacing... / Waiting for iRacing... (Ctrl+C)");
void OpenConfig()
{
    if (!OperatingSystem.IsWindows()) return;
    try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo($"http://localhost:{port}/config") { UseShellExecute = true }); }
    catch (Exception) { } // sin navegador por defecto: la URL ya sale en la consola
}
if (store.FirstRun) app.Lifetime.ApplicationStarted.Register(OpenConfig);
try { app.Run(); }
catch (IOException)
{
    // Que la ventana no se cierre de golpe si se ha abierto dos veces
    Console.WriteLine($"\nNo se puede usar el puerto {port}. Lo más probable es que PitBanner ya esté abierto.");
    Console.WriteLine($"Port {port} is in use. PitBanner is probably already open.");
    Console.WriteLine("Pulsa Intro para cerrar / Press Enter to close.");
    Console.ReadLine();
}

/// Lee la telemetría 30 veces por segundo y guarda el último estado listo para pintar.
class Feed(Func<Frame?> read)
{
    readonly RaceEngine engine = new();
    public volatile Overlay Current = Overlay.Off;

    public async Task Loop(CancellationToken stop, bool log)
    {
        var on = false;
        string? lastError = null;
        while (!stop.IsCancellationRequested)
        {
            try
            {
                var frame = read();
                Current = frame == null ? Overlay.Off : engine.Update(frame);
                lastError = null;
                if (log && on != Current.On)
                {
                    on = Current.On;
                    Console.WriteLine(on ? "iRacing conectado / connected" : "iRacing desconectado / disconnected");
                }
            }
            catch (Exception e)
            {
                Current = Overlay.Off;
                if (e.Message != lastError) Console.WriteLine($"Error: {lastError = e.Message}");
            }
            try { await Task.Delay(33, stop); } catch (OperationCanceledException) { }
        }
    }
}
