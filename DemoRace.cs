using System.Diagnostics;

/// Carrera inventada (vueltas de 40 s) para colocar y probar el overlay sin abrir iRacing.
class DemoRace
{
    const int Cars = 18, Laps = 8;
    const double LapTime = 40;
    static readonly string[] Names = ["Marco Vidal", "Tom Eriksen", "Lucía Ferrán", "Piotr Zawada", "Gabos", "Hugo Lemaire",
        "Dani Robledo", "Ana Whitlock", "Sven Aalto", "Iker Montes", "Paul Brandt", "Rita Calado", "Joel Norberg",
        "Max Tillman", "Nico Sartori", "Erik Duarte", "Leo Vance", "Bruno Kessel"];

    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly Dictionary<int, Driver> drivers = Enumerable.Range(0, Cars)
        .ToDictionary(i => i, i => new Driver(i, Names[i], (7 + i * 5).ToString(), 1, false));

    static double Position(int i, double t) =>
        -0.004 * (i + 1) + Math.Max(0, t - i * 0.15) / (LapTime + i * 0.05) + 0.006 * Math.Clamp(t / 30, 0, 1) * Math.Sin(t / 17 + i * 2.1);

    public Frame Read()
    {
        var total = LapTime * Laps + 45;
        var time = clock.Elapsed.TotalSeconds;
        var t = time % total - 5; // 5 s de parrilla
        var pos = Enumerable.Range(0, Cars).Select(i => t < 0 ? -0.004 * (i + 1) : Position(i, t)).ToArray();
        var rank = pos.Select(p => pos.Count(q => q > p) + 1).ToArray();
        return new Frame
        {
            SessionNum = (int)(time / total), SessionType = "Race", Me = 4, Time = time % total,
            State = t < 0 ? 3 : pos.Max() >= Laps ? 5 : 4,
            LapsTotal = Laps, Incidents = t < 20 ? 0 : t < 50 ? 1 : 5, IncidentLimit = "17", EstLap = LapTime,
            Pct = pos.Select(p => (float)(p - Math.Floor(p))).ToArray(),
            Lap = pos.Select(p => (int)Math.Floor(p) + 1).ToArray(),
            ClassPos = rank, Surface = Enumerable.Repeat(3, Cars).ToArray(), Pit = new bool[Cars],
            Last = pos.Select((p, i) => p < 1 ? -1f : (float)(LapTime + i * .05 + .4 * Math.Sin(Math.Floor(p) * 2 + i))).ToArray(),
            Best = pos.Select((p, i) => p < 1 ? -1f : (float)(LapTime + i * .05 - (p < 3 ? .2 : .4))).ToArray(),
            Drivers = drivers
        };
    }
}
