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

record Overlay(bool On, string Type = "", int Pos = 0, int Of = 0, int? Gained = null,
    Neighbor? Ahead = null, Neighbor? Behind = null, double? Last = null, double? Best = null,
    string Remain = "", string RemainLabel = "", int Incidents = 0, string IncidentLimit = "", bool Finished = false,
    int Event = 0, bool EventGood = false) // Event sube con cada cambio de posición confirmado
{
    public static readonly Overlay Off = new(false);
}
