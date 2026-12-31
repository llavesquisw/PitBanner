/// Convierte la telemetría en lo que se pinta: posición en tu clase y diferencias reales de tiempo.
///
/// La diferencia en carrera se mide como en la tele: la pista se divide en 200 puntos, se apunta cuándo
/// pasa cada coche por cada uno, y se restan las horas de paso por el mismo punto.
class RaceEngine
{
    const int Points = 200, Ring = Points * 2;

    class Car
    {
        public double Progress, Time, MismatchSince = -1; // Progress = vueltas + fracción de vuelta
        public int Offset;                                // desfase con el contador de vueltas de iRacing
        public bool InWorld;
        public readonly (long Point, double Time)[] Passes = Enumerable.Repeat((-1L, 0d), Ring).ToArray();
        public long LastPoint = -1;
    }

    readonly Dictionary<int, Car> cars = [];
    readonly Dictionary<bool, (int Idx, Queue<(double Time, double Gap)> Log)> trends = [];
    int session = -1, prevState, startPos;
    double prevTime, crossedLine = -99;
    (Neighbor? Ahead, Neighbor? Behind)? frozen;
    int confirmedPos, candidatePos, eventId;
    double candidateSince;
    bool eventGood;

    public Overlay Update(Frame f)
    {
        if (f.SessionNum != session || f.Time < prevTime - 1) Reset(f);
        prevTime = f.Time;
        if (!f.Drivers.TryGetValue(f.Me, out var me) || f.Me >= f.Pct.Length) return Overlay.Off;

        Track(f);
        var race = f.SessionType.Contains("Race", StringComparison.OrdinalIgnoreCase);
        var rivals = f.Drivers.Values.Where(d => !d.Skip && d.ClassId == me.ClassId && d.Idx < f.Pct.Length).ToList();
        var order = Order(f, rivals, race);
        var i = order.IndexOf(f.Me);
        var racing = race && f.State >= 4;

        if (race && f.State == 4 && prevState is > 0 and < 4 && i >= 0) startPos = i + 1;
        prevState = f.State;
        if (race && f.State == 4 && i >= 0) DetectPass(i + 1, f.Time);

        Neighbor? ahead = null, behind = null;
        if (i >= 0)
        {
            ahead = i > 0 ? Rival(f, order[i - 1], i, race, racing, true) : null;
            behind = i < order.Count - 1 ? Rival(f, order[i + 1], i + 2, race, racing, false) : null;
        }

        // Al cruzar la meta se congelan las diferencias: en la vuelta de enfriamiento ya no significan nada.
        var finished = race && (frozen != null || f.State >= 5 && crossedLine >= f.Time - 1);
        if (finished) (ahead, behind) = frozen ??= (ahead, behind);

        var (remain, label) = Remaining(f, finished);
        return new Overlay(true, race ? "Carrera" : f.SessionType.Contains("Qual") ? "Clasificación" : "Práctica",
            i + 1, rivals.Count, racing && startPos > 0 && i >= 0 ? startPos - (i + 1) : null, ahead, behind,
            Lap(f.Last, f.Me), Lap(f.Best, f.Me), remain, label, f.Incidents,
            int.TryParse(f.IncidentLimit, out _) ? f.IncidentLimit : "", finished, eventId, eventGood);
    }

    /// Una posición cuenta cuando se mantiene 1,5 s: yendo en paralelo no debe sonar una y otra vez.
    void DetectPass(int pos, double now)
    {
        if (pos != candidatePos) (candidatePos, candidateSince) = (pos, now);
        if (pos == confirmedPos || now - candidateSince < 1.5) return;
        if (confirmedPos > 0) { eventId++; eventGood = pos < confirmedPos; }
        confirmedPos = pos;
    }

    void Reset(Frame f)
    {
        cars.Clear(); trends.Clear();
        session = f.SessionNum; prevState = 0; startPos = 0; crossedLine = -99; frozen = null;
        confirmedPos = candidatePos = 0;
    }

    void Track(Frame f)
    {
        var offsets = cars.Values.Select(c => c.Offset).Order().ToList();
        var common = offsets.Count > 0 ? offsets[offsets.Count / 2] : 0;

        foreach (var d in f.Drivers.Values)
        {
            if (d.Skip || d.Idx >= f.Pct.Length) continue;
            var pct = f.Pct[d.Idx];
            if (pct < 0 || f.Surface[d.Idx] < 0) { if (cars.TryGetValue(d.Idx, out var gone)) gone.InWorld = false; continue; }

            if (!cars.TryGetValue(d.Idx, out var c)) cars[d.Idx] = c = new Car();
            if (!c.InWorld)
            {
                c.InWorld = true;
                c.Offset = common;
                c.Progress = f.Lap[d.Idx] + pct - common;
                c.Time = f.Time;
                c.LastPoint = (long)Math.Floor(c.Progress * Points);
                c.MismatchSince = -1;
                continue;
            }

            var step = pct - (c.Progress - Math.Floor(c.Progress));
            if (step < -0.5) step += 1; else if (step > 0.5) step -= 1;
            var next = c.Progress + step;
            if (d.Idx == f.Me && Math.Floor(next) > Math.Floor(c.Progress)) crossedLine = f.Time;

            var point = (long)Math.Floor(next * Points);
            if (point - c.LastPoint is > 0 and <= 10)
                for (var p = c.LastPoint + 1; p <= point; p++)
                {
                    var t = c.Time + (f.Time - c.Time) * ((double)p / Points - c.Progress) / step;
                    c.Passes[Mod(p)] = (p, t);
                }
            c.LastPoint = Math.Max(point, c.LastPoint);
            if (point < c.LastPoint - 10) c.LastPoint = point;
            c.Progress = next;
            c.Time = f.Time;

            // Si el contador de vueltas de un coche se separa del resto (remolque, reconexión), se corrige.
            c.Offset = (int)Math.Round(f.Lap[d.Idx] + pct - c.Progress);
            if (c.Offset == common) c.MismatchSince = -1;
            else if (c.MismatchSince < 0) c.MismatchSince = f.Time;
            else if (f.Time - c.MismatchSince > 15) c.InWorld = false;
        }
    }

    List<int> Order(Frame f, List<Driver> rivals, bool race)
    {
        var ids = rivals.Select(d => d.Idx);
        if (!race) return ids.Where(i => f.Best[i] > 0).OrderBy(i => f.Best[i]).ToList();
        // En carrera, orden en vivo por distancia. Tras la bandera (o antes de la salida) manda el oficial.
        if (f.State != 4 && f.ClassPos[f.Me] > 0) return ids.Where(i => f.ClassPos[i] > 0).OrderBy(i => f.ClassPos[i]).ToList();
        return ids.Where(cars.ContainsKey).OrderByDescending(i => cars[i].Progress).ToList();
    }

    Neighbor Rival(Frame f, int idx, int pos, bool race, bool racing, bool ahead)
    {
        double? gap = null; var laps = 0;
        if (!race) gap = Math.Abs(f.Best[idx] - f.Best[f.Me]);
        else if (racing && cars.TryGetValue(idx, out var other) && cars.TryGetValue(f.Me, out var mine))
            (gap, laps) = ahead ? Gap(other, mine, f.EstLap) : Gap(mine, other, f.EstLap);
        var d = f.Drivers[idx];
        return new(pos, d.Number, d.Name, gap, laps, racing ? Trend(ahead, idx, f.Time, laps > 0 ? null : gap) : null, f.Pit[idx]);
    }

    static (double?, int) Gap(Car front, Car back, double estLap)
    {
        var distance = front.Progress - back.Progress;
        if (distance >= 1) return (null, (int)distance);
        for (var p = back.LastPoint; p > back.LastPoint - 4 && p >= 0; p--)
        {
            var a = front.Passes[Mod(p)]; var b = back.Passes[Mod(p)];
            if (a.Point == p && b.Point == p) return (Math.Max(0, b.Time - a.Time), 0);
        }
        return (Math.Max(0, distance * estLap), 0); // aún sin historial: estimación por distancia
    }

    /// Cambio de la diferencia en los últimos 15 s. Negativo = os estáis acercando.
    double? Trend(bool ahead, int idx, double now, double? gap)
    {
        if (gap == null) { trends.Remove(ahead); return null; }
        if (!trends.TryGetValue(ahead, out var t) || t.Idx != idx) trends[ahead] = t = (idx, new());
        t.Log.Enqueue((now, gap.Value));
        while (t.Log.Peek().Time < now - 15) t.Log.Dequeue();
        return now - t.Log.Peek().Time < 8 ? null : gap - t.Log.Peek().Gap;
    }

    static (string, string) Remaining(Frame f, bool finished)
    {
        if (finished) return ("META", "Fin de carrera");
        if (f.LapsTotal is > 0 and < 32767)
            return ($"{Math.Clamp(f.Lap[f.Me], 0, f.LapsTotal)}/{f.LapsTotal}", "Vuelta");
        if (f.TimeRemain is >= 0 and < 604800)
        {
            var t = TimeSpan.FromSeconds(f.TimeRemain);
            return (t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t:mm\\:ss}" : $"{t:mm\\:ss}", "Quedan");
        }
        return (Math.Max(0, f.Lap[f.Me]).ToString(), "Vuelta");
    }

    static double? Lap(float[] times, int i) => times[i] > 0 ? Math.Round(times[i], 3) : null;
    static int Mod(long p) => (int)((p % Ring + Ring) % Ring);
}
