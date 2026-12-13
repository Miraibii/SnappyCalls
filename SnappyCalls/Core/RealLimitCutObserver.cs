namespace SnappyCalls.Core;

// Transport-free server adapter. It returns assignments only; no native/public chat interface exists.
internal sealed class RealLimitCutObserver
{
    private LimitCutObserver solver = new();
    private bool phaseSeen;
    private bool p4;
    private bool collecting;
    private HashSet<uint> numberedOwners = [];
    internal bool CanDeliver { get; private set; }
    internal string Status { get; private set; } = "LC: waiting for observed P3 start";
    internal void Reset() { solver = new(); phaseSeen = p4 = collecting = false; numberedOwners.Clear(); CanDeliver = false; Status = "LC: waiting for observed P3 start"; }

    internal LimitCutAssignment[] Observe(CombatSnapshot frame, LimitCutClone[] clones,
        IReadOnlySet<uint> alivePartyIds, bool calibrated, bool reliable, bool enabled)
    {
        CanDeliver = false;
        if (frame.Territory != UmadDutyIds.Territory || !frame.InCombat) { Reset(); return []; }
        if (frame.Actors.Any(a => a.BaseId == AnoMechP4Ids.Kefka && a.ActionId == AnoMechP4Ids.Opener)) p4 = true;
        if (p4) return [];
        if (frame.Actors.Count(a => a.BaseId == UmadLimitCutIds.Boss && a.ActionId == UmadLimitCutIds.PhaseStart &&
            a.ElapsedSeconds is >= 0 and <= .75f && a.TotalSeconds > 0) == 1) phaseSeen = true;
        if (!phaseSeen || !enabled) { Status = enabled ? "LC: P3 start not observed" : "LC disabled"; return []; }
        if (!collecting && !clones.Any(c => c.BaseId == UmadLimitCutIds.Clone &&
            Math.Sqrt(Math.Pow(c.X - 100, 2) + Math.Pow(c.Z - 100, 2)) is >= 18.5 and <= 21.5))
        { Status = "LC: P3 observed; waiting for sequential clone placement"; return []; }
        collecting = true;
        var numbers = frame.Lockons.Where(m => UmadLimitCutIds.Number(m.MarkerId) != 0).ToArray();
        var context = frame.Actors.Count(a => a.BaseId == UmadLimitCutIds.Boss) == 1;
        var rosterValid = alivePartyIds.Count == 8 && alivePartyIds.All(id => id != 0) && alivePartyIds.Contains(frame.LocalPlayerId);
        var ownersValid = numbers.All(m => alivePartyIds.Contains(m.EntityId));
        var safe = reliable && calibrated && rosterValid && ownersValid &&
            (numberedOwners.Count == 0 || numberedOwners.SetEquals(alivePartyIds));
        var calls = solver.Observe(new(frame.TimeSeconds, context, frame.LocalPlayerId, clones, numbers, safe));
        if (calls.Length == 8) numberedOwners = numbers.Select(m => m.EntityId).ToHashSet();
        CanDeliver = safe && context && solver.Fault == null;
        Status = !safe ? "LC suppressed: calibration, marker stream or eight-player roster invalid"
            : solver.Issued ? "LC: all eight DN/Zenith targets issued once" : solver.Status;
        return calls;
    }
}
