namespace SnappyCalls.Core;

// Dedicated explicit practice data. These are position observations, not action-effect events.
internal sealed record LimitCutClone(uint EntityId, uint BaseId, float X, float Z);
internal sealed record LimitCutFrame(double TimeSeconds, bool ContextConfirmed, uint LocalPlayerId,
    LimitCutClone[] Clones, LockonObservation[] Markers, bool StreamReliable = true);
internal sealed record LimitCutAssignment(int Number, string WaymarkPair, double AngleDegrees)
{
    // Match the DN Zenith macro spelling without changing geometric sector identities.
    internal string MacroText => $"{Number} -> " + (WaymarkPair switch
    {
        "A1" => "1A", "B2" => "2B", "C3" => "3C", "D4" => "4D", _ => WaymarkPair,
    });
}
internal sealed class LimitCutRecording
{
    public int Version { get; set; } = 1;
    public string PluginVersion { get; set; } = "0.7.5.0";
    public string Kind { get; set; } = "LimitCutPositionTest";
    public string Source { get; set; } = "AnoMech explicit practice";
    public DateTimeOffset StartedUtc { get; set; }
    public LimitCutFrame[] Frames { get; set; } = [];
    public RecordedCallout[] EchoRequests { get; set; } = [];
    public bool Truncated { get; set; }

    internal void Validate()
    {
        if (PluginVersion == null || PluginVersion.Length > 30 || Source == null || Source.Length > 200 || Version != 1 || Kind != "LimitCutPositionTest" || Frames == null || Frames.Length > 2400 ||
            EchoRequests == null || EchoRequests.Length > 9) throw new InvalidDataException("Invalid LC recording bounds.");
        double previous = -1;
        foreach (var frame in Frames)
        {
            if (!LimitCutObserver.ValidFrame(frame) || frame.TimeSeconds < previous) throw new InvalidDataException("Invalid LC observation.");
            previous = frame.TimeSeconds;
        }
        if (EchoRequests.Any(c => c == null || c.Destination != "Echo" || !double.IsFinite(c.ObservedAtSeconds) ||
            !double.IsFinite(c.EchoRequestedAtSeconds) || c.ObservedAtSeconds < 0 || c.EchoRequestedAtSeconds < c.ObservedAtSeconds ||
            c.Text == null || c.Text.Length > 100)) throw new InvalidDataException("Invalid LC Echo requests.");
    }
}

// Requires a complete number permutation and unambiguous consecutive perimeter placements.
// Practice and the guarded real-duty adapter share this pure solver; transport permissions are enforced by their owners.
internal sealed class LimitCutObserver
{
    private readonly Dictionary<uint, (double At, double Angle)> candidates = [];
    private readonly HashSet<uint> placed = [];
    private readonly List<(double At, double Angle)> order = [];
    private readonly Dictionary<int, uint> numbers = [];
    private double lastTime = -1;
    internal string? Fault { get; private set; }
    internal int CloneCount => order.Count;
    internal int NumberCount => numbers.Count;
    internal int? LocalNumber { get; private set; }
    internal bool Issued { get; private set; }
    internal bool? BossClockwise { get; private set; }
    internal double? FirstAngle => order.Count > 0 ? order[0].Angle : null;
    internal string Status => Fault != null ? "LC unresolved: " + Fault : Issued ? "LC: eight DN/Zenith targets computed once; Stop + Save before another exercise"
        : $"LC: {CloneCount}/8 placements, {NumberCount}/8 numbers; waiting for reliable observations";

    internal LimitCutAssignment[] Observe(LimitCutFrame frame)
    {
        if (Fault != null || Issued) return [];
        if (!ValidFrame(frame)) { Fault = "Invalid or oversized position frame"; return []; }
        if (!frame.StreamReliable) { Fault = "Marker observer unavailable or lost events"; return []; }
        if (lastTime >= 0 && (frame.TimeSeconds < lastTime || order.Count > 0 && frame.TimeSeconds - lastTime > .75))
        { Fault = "Observation clock gap; restart the capture before the exercise"; return []; }
        lastTime = frame.TimeSeconds;
        if (!frame.ContextConfirmed)
        {
            if (order.Count > 0) Fault = "P3 LC boss context disappeared before completion";
            return [];
        }
        var clones = frame.Clones.Where(c => c.BaseId == UmadLimitCutIds.Clone).ToArray();
        if (clones.GroupBy(c => c.EntityId).Any(g => g.Count() > 1)) { Fault = "Duplicate clone entity"; return []; }
        var newlyStable = new List<(uint Entity, double Angle)>();
        var current = new HashSet<uint>();
        foreach (var clone in clones)
        {
            if (placed.Contains(clone.EntityId)) continue;
            var x = clone.X - UmadLimitCutIds.CenterX;
            var z = clone.Z - UmadLimitCutIds.CenterZ;
            var radius = Math.Sqrt(x * x + z * z);
            if (radius is < 18.5 or > 21.5) continue;
            var angle = Wrap(Math.Atan2(x, -z) * 180 / Math.PI);
            var snapped = Wrap(Math.Round(angle / 45) * 45);
            if (Math.Abs(Difference(angle - snapped)) > 3) continue;
            current.Add(clone.EntityId);
            if (!candidates.TryGetValue(clone.EntityId, out var old) || Math.Abs(Difference(angle - old.Angle)) > 1)
                candidates[clone.EntityId] = (frame.TimeSeconds, angle);
            else if (frame.TimeSeconds - old.At >= .04) newlyStable.Add((clone.EntityId, snapped));
        }
        foreach (var id in candidates.Keys.Where(id => !current.Contains(id)).ToArray()) candidates.Remove(id);
        if (newlyStable.Count > 1) { Fault = "Several new clones appeared together; start capture before the scenario"; return []; }
        if (newlyStable.Count == 1)
        {
            var clone = newlyStable[0];
            if (order.Count > 0)
            {
                var interval = frame.TimeSeconds - order[^1].At;
                var step = Difference(clone.Angle - order[^1].Angle);
                if (interval is < 1 or > 3.2 || Math.Abs(Math.Abs(step) - 45) > 3 ||
                    BossClockwise.HasValue && BossClockwise.Value != (step > 0))
                { Fault = "Clone order, interval or rotation is inconsistent"; return []; }
                BossClockwise ??= step > 0;
            }
            placed.Add(clone.Entity); candidates.Remove(clone.Entity);
            order.Add((frame.TimeSeconds, clone.Angle));
        }
        foreach (var marker in frame.Markers)
        {
            var number = UmadLimitCutIds.Number(marker.MarkerId);
            if (number == 0) continue;
            if (order.Count < 3) { Fault = "Numbers arrived before clone synchronization; restart capture before the exercise"; return []; }
            if (frame.TimeSeconds - marker.TimeSeconds is < -.01 or > .75)
            { Fault = "Number marker was first observed late"; return []; }
            if (numbers.TryGetValue(number, out var owner))
            {
                if (owner != marker.EntityId) { Fault = "One number has multiple owners"; return []; }
                continue;
            }
            if (numbers.ContainsValue(marker.EntityId)) { Fault = "One actor has multiple numbers"; return []; }
            numbers[number] = marker.EntityId;
            if (marker.EntityId == frame.LocalPlayerId) LocalNumber = number;
        }
        if (numbers.Count != 8 || order.Count < 3 || !BossClockwise.HasValue) return [];
        var result = Assign(order[0].Angle, BossClockwise.Value);
        Issued = result.Length == 8;
        return result;
    }

    internal static LimitCutAssignment[] Assign(double firstBossAngle, bool bossClockwise)
    {
        if (!double.IsFinite(firstBossAngle)) return [];
        var snapped = Wrap(Math.Round(firstBossAngle / 45) * 45);
        if (Math.Abs(Difference(firstBossAngle - snapped)) > 3) return [];
        var playerDirection = bossClockwise ? -1 : 1;
        var start = snapped + 180 + playerDirection * 22.5;
        string[] pairs = ["A2", "B2", "B3", "C3", "C4", "D4", "D1", "A1"];
        return Enumerable.Range(0, 8).Select(i =>
        {
            var angle = Wrap(start + i * 45 * playerDirection);
            var index = (int)Math.Round(Wrap(angle - 22.5) / 45) % 8;
            return new LimitCutAssignment(i + 1, pairs[index], angle);
        }).ToArray();
    }

    internal static bool ValidFrame(LimitCutFrame? frame) => frame != null && double.IsFinite(frame.TimeSeconds) && frame.TimeSeconds >= 0 &&
        frame.Clones != null && frame.Clones.Length <= 16 && frame.Markers != null && frame.Markers.Length <= 4096 &&
        frame.Clones.All(c => c != null && c.EntityId != 0 && float.IsFinite(c.X) && float.IsFinite(c.Z)) &&
        frame.Markers.All(m => m.EntityId != 0 && double.IsFinite(m.TimeSeconds));

    private static double Wrap(double angle) => (angle % 360 + 360) % 360;
    private static double Difference(double angle) => (angle % 360 + 540) % 360 - 180;
}
