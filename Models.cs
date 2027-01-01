record Driver(int Idx, string Name, string Number, int ClassId, bool Skip);

/// Una "foto" de la telemetría. Los arrays van indexados por CarIdx.
class Frame
{
    public int SessionNum, State, Me = -1, LapsTotal, LapsRemain, Incidents;
    public string SessionType = "", IncidentLimit = "";
    public double Time, TimeRemain, EstLap = 90;
    public float[] Pct = [], Best = [], Last = [];
    public int[] Lap = [], ClassPos = [], Surface = [];
    public bool[] Pit = [];
    public Dictionary<int, Driver> Drivers = [];
}

record Neighbor(int Pos, string Number, string Name, double? Gap, int Laps, double? Trend, bool Pit);

/// Kind es el nombre del sonido: gana, pierde, choque, salida, mejor o meta.
record SoundEvent(int Id, string Kind);

record Overlay(bool On, string Type = "", int Pos = 0, int Of = 0, int? Gained = null,
    Neighbor? Ahead = null, Neighbor? Behind = null, double? Last = null, double? Best = null,
    string Remain = "", string RemainLabel = "", int Incidents = 0, string IncidentLimit = "", bool Finished = false,
    SoundEvent[]? Events = null) // los últimos sucesos; el Id no se repite nunca
{
    public static readonly Overlay Off = new(false);
}
