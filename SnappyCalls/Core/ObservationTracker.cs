namespace SnappyCalls.Core;

internal readonly record struct CastObservation(ulong ActorId, uint DataId, uint ActionId, float ElapsedSeconds, float TotalSeconds);
internal readonly record struct StatusObservation(uint StatusId, float RemainingSeconds, uint SourceId, ushort Param = 0);

// Polls snapshots, not game pointers. A long status is classified once, even after its timer crosses 18s.
internal sealed class ObservationTracker(EncounterIds ids, EncounterState state)
{
    private readonly Dictionary<ulong, CastObservation> casts = [];
    private readonly Dictionary<(uint Id, uint Source), float> statuses = [];
    private readonly Dictionary<uint, Trigger> actionMap = ids.Actions.SelectMany(p => p.Value.Select(id => (id, p.Key))).ToDictionary(p => p.id, p => p.Key);
    private readonly Dictionary<uint, DebuffKind> statusMap = ids.StatusMappings().ToDictionary(p => p.Id, p => p.Kind);
    private double debuffDeadline;
    private ulong exdeathActor;
    private bool initialized;
    private double lastFrame;

    internal List<Trigger> Observe(IReadOnlyList<CastObservation> currentCasts, IReadOnlyList<StatusObservation> currentStatuses, double now)
    {
        var accepted = new List<Trigger>();
        if (initialized && now - lastFrame > 1.0 && state.Started)
            state.Fail("Combat observation gap exceeded one second. Wait for the next pull.");
        lastFrame = now;

        var presentActors = new HashSet<ulong>();
        foreach (var cast in currentCasts.OrderBy(c => actionMap.TryGetValue(c.ActionId, out var t) && Mechanics.Boss(t) == BossKind.Exdeath ? 0 : 1))
        {
            if (!actionMap.TryGetValue(cast.ActionId, out var trigger) || !ids.Actors(Mechanics.Boss(trigger)).Contains(cast.DataId)) continue;
            presentActors.Add(cast.ActorId);
            var fresh = !casts.TryGetValue(cast.ActorId, out var previous) || previous.ActionId != cast.ActionId || cast.ElapsedSeconds + 0.1f < previous.ElapsedSeconds;
            casts[cast.ActorId] = cast;
            if (!fresh) continue;
            if (trigger is Trigger.ExDeathReal or Trigger.ExDeathFake)
            {
                if (!state.Started && cast.ElapsedSeconds > 0.75f)
                {
                    state.Fail("Opening Exdeath was observed late. Wait for the next pull.");
                    continue;
                }
                debuffDeadline = now + Math.Max(0, cast.TotalSeconds - cast.ElapsedSeconds) + ids.DebuffCorrelationSeconds;
                exdeathActor = cast.ActorId;
            }
            if (state.Apply(trigger)) accepted.Add(trigger);
        }
        foreach (var actor in casts.Keys.Where(a => !presentActors.Contains(a)).ToArray()) casts.Remove(actor);

        var presentStatuses = new HashSet<(uint, uint)>();
        var freshStatuses = new List<(Trigger Trigger, uint Source)>();
        foreach (var status in currentStatuses)
        {
            if (!statusMap.TryGetValue(status.StatusId, out var kind) || !float.IsFinite(status.RemainingSeconds) || status.RemainingSeconds <= 0) continue;
            var key = (status.StatusId, status.SourceId);
            presentStatuses.Add(key);
            var fresh = !statuses.TryGetValue(key, out var previous) || status.RemainingSeconds > previous + 1.0f;
            statuses[key] = status.RemainingSeconds;
            // Existing statuses on first observation cannot be safely classified from their decayed duration.
            if (!fresh || !initialized) continue;
            freshStatuses.Add((Mechanics.DebuffTrigger(kind, status.RemainingSeconds < ids.ShortLongThresholdSeconds), status.SourceId));
        }
        foreach (var key in statuses.Keys.Where(k => !presentStatuses.Contains(k)).ToArray()) statuses.Remove(key);
        initialized = true;

        if (state.AwaitingDebuff && now > debuffDeadline)
            state.Fail("No new local debuff in the Exdeath correlation window. Check status IDs and timing.");
        if (state.AwaitingDebuff && now <= debuffDeadline)
        {
            var candidates = freshStatuses.Where(s => !ids.RequireMatchingStatusSource || s.Source == exdeathActor).ToArray();
            if (candidates.Length > 1) state.Fail("Multiple new mechanic debuffs in one window; attribution is ambiguous.");
            else if (candidates.Length == 1 && state.Apply(candidates[0].Trigger)) accepted.Add(candidates[0].Trigger);
        }
        return accepted;
    }
}
