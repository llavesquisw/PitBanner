using System.Text.Json;
using System.Text.RegularExpressions;

/// Lo que cada streamer puede cambiar desde /config.
class Canal
{
    public string Idioma { get; set; } = ""; // es, en o vacío: el del navegador
    public string Nombre { get; set; } = "Tu canal";
    public string[] Mensajes { get; set; } = ["twitch.tv/tu_canal"];
    public int Segundos { get; set; } = 8;
    public string Acento { get; set; } = "#19c8ff";
    public string Texto { get; set; } = "#ffffff";
    public string Fondo { get; set; } = "#060c18";
    public int Opacidad { get; set; } = 90;
    public bool Practica { get; set; } = true;
    public bool Delante { get; set; } = true;
    public bool Detras { get; set; } = true;
    public bool Ultima { get; set; } = true;
    public bool Restante { get; set; } = true;
    public bool Incidentes { get; set; } = true;

    public bool SonidoGana { get; set; } = true;
    public bool SonidoPierde { get; set; } = true;
    public bool SonidoChoque { get; set; } = true;
    public bool SonidoSalida { get; set; } // apagado de serie: un 1x cae cada dos por tres
    public bool SonidoMejor { get; set; } = true;
    public bool SonidoMeta { get; set; } = true;
    public int Volumen { get; set; } = 60;

    public Canal Clean()
    {
        static string Color(string? c, string def) => c != null && Regex.IsMatch(c, "^#[0-9a-fA-F]{6}$") ? c : def;
        static string Cut(string? s, int max) => (s ?? "").Trim() is var t && t.Length > max ? t[..max] : t;
        if (Idioma is not ("es" or "en")) Idioma = "";
        Nombre = Cut(Nombre, 40);
        Mensajes = (Mensajes ?? []).Select(m => Cut(m, 80)).Where(m => m != "").Take(20).ToArray();
        Segundos = Math.Clamp(Segundos, 3, 120);
        Volumen = Math.Clamp(Volumen, 0, 100);
        Opacidad = Math.Clamp(Opacidad, 0, 100);
        Acento = Color(Acento, "#19c8ff"); Texto = Color(Texto, "#ffffff"); Fondo = Color(Fondo, "#060c18");
        return this;
    }
}

/// Guarda la configuración en %APPDATA%\PitBanner, para que actualizar el programa no la borre.
class Store
{
    public static readonly string[] Sounds = ["gana", "pierde", "choque", "salida", "mejor", "meta"];
    static readonly Dictionary<string, string> Files =
        Sounds.ToDictionary(s => s, _ => ".wav").Append(new("logo", ".png")).Append(new("banner", ".png")).ToDictionary();
    readonly string dir;
    readonly JsonSerializerOptions json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public bool FirstRun { get; }
    public string Folder => dir;
    public long Version { get; private set; } = DateTime.UtcNow.Ticks;

    public Store(string? folder = null)
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        dir = folder ?? Path.Combine(appData, "PitBanner");
        Directory.CreateDirectory(dir);
        // El programa se llamaba GabosTiming: recupera los ajustes de entonces.
        var old = Path.Combine(appData, "GabosTiming");
        if (folder == null && !File.Exists(PathOf("canal.json")) && File.Exists(Path.Combine(old, "canal.json")))
            foreach (var path in Directory.GetFiles(old))
                File.Copy(path, PathOf(Path.GetFileName(path)), true);
        FirstRun = !File.Exists(PathOf("canal.json"));
        if (!FirstRun) return;
        // Primera vez: aprovecha lo que haya en la carpeta desde la que se arranca.
        foreach (var name in new[] { "canal.json", "logo.png", "banner.png" })
            if (File.Exists(name) && !File.Exists(PathOf(name))) File.Copy(name, PathOf(name));
    }

    string PathOf(string name) => Path.Combine(dir, name);

    public Canal Load()
    {
        try
        {
            if (File.Exists(PathOf("canal.json")))
            {
                var canal = (JsonSerializer.Deserialize<Canal>(File.ReadAllText(PathOf("canal.json")), json) ?? new()).Clean();
                if (canal.Idioma == "") canal.Idioma = "es"; // guardado por una versión que solo estaba en español
                return canal;
            }
        }
        catch (JsonException e) { Console.WriteLine($"canal.json tiene un error, uso los valores por defecto: {e.Message}"); }
        return new();
    }

    public void Save(Canal canal)
    {
        var tmp = PathOf("canal.json.tmp");
        File.WriteAllText(tmp, JsonSerializer.Serialize(canal.Clean(), json));
        File.Move(tmp, PathOf("canal.json"), true);
        Version = DateTime.UtcNow.Ticks;
    }

    public string? Custom(string name) =>
        Files.TryGetValue(name, out var ext) && File.Exists(PathOf(name + ext)) ? PathOf(name + ext) : null;

    public bool SaveCustom(string name, byte[] data)
    {
        if (!Files.TryGetValue(name, out var ext)) return false;
        byte[] header = ext == ".png" ? [0x89, 0x50, 0x4E, 0x47] : [0x52, 0x49, 0x46, 0x46]; // PNG o RIFF (wav)
        if (!data.AsSpan().StartsWith(header)) return false;
        File.WriteAllBytes(PathOf(name + ext), data);
        Version = DateTime.UtcNow.Ticks;
        return true;
    }

    public void DeleteCustom(string name)
    {
        if (Custom(name) is { } path) File.Delete(path);
        Version = DateTime.UtcNow.Ticks;
    }
}
