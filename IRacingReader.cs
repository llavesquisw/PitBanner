using System.IO.MemoryMappedFiles;
using System.Text;

/// Lee la memoria compartida oficial de iRacing (irsdk). Solo lectura, sin librerías externas.
class IRacingReader(string? file) : IDisposable
{
    const string MapName = @"Local\IRSDKMemMapFileName";
    const int VarHeaderSize = 144;

    record Var(int Type, int Offset, int Count);

    MemoryMappedFile? map;
    MemoryMappedViewAccessor? view;
    Dictionary<string, Var> vars = [];
    byte[] buf = [];
    int infoVersion = -1, varsKey = -1;
    SessionInfo info = new();

    public Frame? Read()
    {
        if (view == null && !Open()) return null;
        if ((view!.ReadInt32(4) & 1) == 0) { Close(); return null; } // status: simulador no conectado

        int numVars = view.ReadInt32(24), varOffset = view.ReadInt32(28), bufLen = view.ReadInt32(36);
        if (HashCode.Combine(numVars, varOffset, bufLen) is var key && key != varsKey)
        {
            LoadVars(numVars, varOffset);
            varsKey = key;
        }
        if (!CopyLatest(bufLen)) return null;

        var version = view.ReadInt32(12);
        if (version != infoVersion)
        {
            var raw = new byte[view.ReadInt32(16)];
            view.ReadArray(view.ReadInt32(20), raw, 0, raw.Length);
            info = SessionInfo.Parse(Decode(raw));
            infoVersion = version;
        }

        var num = Int("SessionNum");
        return new Frame
        {
            SessionNum = num,
            SessionType = info.SessionTypes.GetValueOrDefault(num, ""),
            State = Int("SessionState"),
            Me = Int("PlayerCarIdx", -1),
            Time = Double("SessionTime"),
            TimeRemain = Double("SessionTimeRemain"),
            LapsTotal = Int("SessionLapsTotal"),
            LapsRemain = Int("SessionLapsRemainEx"),
            Incidents = Int("PlayerCarMyIncidentCount"),
            IncidentLimit = info.IncidentLimit,
            EstLap = info.EstLap,
            Pct = Floats("CarIdxLapDistPct"),
            Best = Floats("CarIdxBestLapTime"),
            Last = Floats("CarIdxLastLapTime"),
            Lap = Ints("CarIdxLap"),
            ClassPos = Ints("CarIdxClassPosition"),
            Surface = Ints("CarIdxTrackSurface"),
            Pit = Bools("CarIdxOnPitRoad"),
            Drivers = info.Drivers
        };
    }

    bool Open()
    {
        try
        {
            map = file != null ? MemoryMappedFile.CreateFromFile(file, FileMode.Open)
                : OperatingSystem.IsWindows() ? MemoryMappedFile.OpenExisting(MapName, MemoryMappedFileRights.Read)
                : null;
            view = map?.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            return view != null;
        }
        catch (FileNotFoundException) { return false; } // iRacing no está abierto
    }

    void Close()
    {
        view?.Dispose(); map?.Dispose();
        view = null; map = null;
        infoVersion = varsKey = -1;
    }

    void LoadVars(int count, int offset)
    {
        vars = [];
        var h = new byte[VarHeaderSize];
        for (var i = 0; i < count; i++)
        {
            view!.ReadArray(offset + i * VarHeaderSize, h, 0, h.Length);
            var name = Encoding.ASCII.GetString(h, 16, 32).TrimEnd('\0');
            vars[name] = new(BitConverter.ToInt32(h, 0), BitConverter.ToInt32(h, 4), BitConverter.ToInt32(h, 8));
        }
    }

    /// iRacing rota entre varios buffers: se copia el más nuevo y se comprueba que no cambió a mitad.
    bool CopyLatest(int bufLen)
    {
        if (buf.Length != bufLen) buf = new byte[bufLen];
        var numBuf = view!.ReadInt32(32);
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var best = Enumerable.Range(0, numBuf).MaxBy(i => view.ReadInt32(48 + i * 16));
            var tick = view.ReadInt32(48 + best * 16);
            view.ReadArray(view.ReadInt32(52 + best * 16), buf, 0, bufLen);
            if (tick == view.ReadInt32(48 + best * 16)) return true;
        }
        return false;
    }

    static string Decode(byte[] raw)
    {
        var end = Array.IndexOf(raw, (byte)0);
        var span = raw.AsSpan(0, end < 0 ? raw.Length : end);
        try { return new UTF8Encoding(false, true).GetString(span); }
        catch (DecoderFallbackException) { return Encoding.Latin1.GetString(span); }
    }

    int Int(string n, int def = 0) => vars.TryGetValue(n, out var v) ? BitConverter.ToInt32(buf, v.Offset) : def;
    double Double(string n) => vars.TryGetValue(n, out var v)
        ? v.Type == 5 ? BitConverter.ToDouble(buf, v.Offset) : BitConverter.ToSingle(buf, v.Offset) : 0;
    T[] Array_<T>(string n, int size, Func<int, T> get) => vars.TryGetValue(n, out var v)
        ? Enumerable.Range(0, v.Count).Select(i => get(v.Offset + i * size)).ToArray() : new T[64];
    float[] Floats(string n) => Array_(n, 4, o => BitConverter.ToSingle(buf, o));
    int[] Ints(string n) => Array_(n, 4, o => BitConverter.ToInt32(buf, o));
    bool[] Bools(string n) => Array_(n, 1, o => buf[o] != 0);

    public void Dispose() => Close();
}

/// Lo justo del YAML de sesión: pilotos, tipo de sesión y límite de incidentes.
class SessionInfo
{
    public Dictionary<int, Driver> Drivers = [];
    public Dictionary<int, string> SessionTypes = [];
    public string IncidentLimit = "";
    public double EstLap = 90;

    public static SessionInfo Parse(string yaml)
    {
        var info = new SessionInfo();
        string section = "", list = "";
        Dictionary<string, string> item = [];

        void Flush()
        {
            string Get(string k) => item.GetValueOrDefault(k, "");
            if (section == "DriverInfo" && list == "Drivers" && int.TryParse(Get("CarIdx"), out var idx))
            {
                int.TryParse(Get("CarClassID"), out var cls);
                info.Drivers[idx] = new(idx, Get("UserName"), Get("CarNumber"), cls,
                    Get("CarIsPaceCar") == "1" || Get("IsSpectator") == "1");
            }
            else if (section == "SessionInfo" && list == "Sessions" && int.TryParse(Get("SessionNum"), out var num))
                info.SessionTypes[num] = Get("SessionType");
            item = [];
        }

        var itemIndent = -1;
        foreach (var line in yaml.Split('\n'))
        {
            var t = line.Trim();
            if (t.Length == 0 || t is "---" or "...") continue;
            var indent = line.Length - line.TrimStart().Length;
            var dash = t.StartsWith("- ");
            if (dash) t = t[2..];
            var colon = t.IndexOf(':');
            if (colon < 0) continue;
            var key = t[..colon].Trim();
            var val = t[(colon + 1)..].Trim().Trim('"');

            if (indent == 0 && !dash) { Flush(); section = key; list = ""; itemIndent = -1; continue; }
            if (list != "" && dash && (itemIndent < 0 || indent == itemIndent)) { Flush(); itemIndent = indent; item[key] = val; continue; }
            if (list != "" && itemIndent >= 0 && indent > itemIndent) { item.TryAdd(key, val); continue; }

            // Clave suelta de la sección, o cabecera de una lista
            if (val == "" && !dash) { Flush(); list = key; itemIndent = -1; }
            if (key == "IncidentLimit") info.IncidentLimit = val;
            if (key == "DriverCarEstLapTime" && double.TryParse(val, out var est) && est > 0) info.EstLap = est;
        }
        Flush();
        return info;
    }
}
