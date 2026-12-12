namespace SnappyCalls.Core;

/// <summary>A fresh, verified-ID cast observation; output policy and transport are deliberately separate.</summary>
internal sealed record UltimateCallout(string EncounterId, string PhaseId, string CallId, string Text, double ObservedAtSeconds);

/// <summary>
/// Converts visible, newly started casts into basic encounter instructions. It does not infer assignments or exact phases
/// from elapsed fight time. The phase ID is the configured source group of the last matching call, including shared groups.
/// </summary>
internal sealed class UltimateCastObserver
{
    private readonly UltimateEncounterDefinition encounter;
    private readonly Dictionary<uint, ActorSnapshot> previous = [];
    private readonly Dictionary<string, double> lastEmission = [];
    private double lastFrame = -1;

    internal string? CurrentPhaseId { get; private set; }
    internal string? Issue { get; private set; }

    internal UltimateCastObserver(UltimateEncounterDefinition encounter)
    {
        if (encounter.Kind != UltimateModuleKind.CastPack)
            throw new ArgumentException("The encounter requires its dedicated observer.", nameof(encounter));
        this.encounter = encounter;
    }

    internal void Reset()
    {
        previous.Clear(); lastEmission.Clear(); lastFrame = -1; CurrentPhaseId = null; Issue = null;
    }

    internal List<UltimateCallout> Observe(CombatSnapshot frame)
    {
        var result = new List<UltimateCallout>();
        if (!frame.InCombat || frame.Territory != encounter.Territory || !double.IsFinite(frame.TimeSeconds) || frame.TimeSeconds < 0)
        { Reset(); return result; }
        if (frame.TimeSeconds < lastFrame)
        { Reset(); Issue = "Observation clock moved backwards; restart the encounter observer."; return result; }
        lastFrame = frame.TimeSeconds;
        if (frame.Actors.Length > 64 || frame.Actors.Select(a => a.EntityId).Distinct().Count() != frame.Actors.Length)
        { previous.Clear(); Issue = "Ambiguous or oversized actor snapshot; no cast calls were generated."; return result; }

        foreach (var actor in frame.Actors)
        {
            if (actor.EntityId == 0 || actor.ActionId == 0 || !NewCast(actor)) continue;
            var call = encounter.Calls.FirstOrDefault(c => c.ActionIds.Contains(actor.ActionId) && c.ActorBaseIds.Contains(actor.BaseId));
            if (call == null) continue;
            if (!float.IsFinite(actor.ElapsedSeconds) || !float.IsFinite(actor.TotalSeconds) || actor.ElapsedSeconds < 0 ||
                actor.ElapsedSeconds > .75f || actor.TotalSeconds <= 0 || actor.TotalSeconds - actor.ElapsedSeconds < 1)
            { Issue = "A matching cast was observed late or without a usable cast timer; its call was omitted."; continue; }

            CurrentPhaseId = call.PhaseId;
            // Some raidwides are cast by two sources (DSR eyes) or cloned helpers in the same onset window.
            // Coalesce those sources without suppressing a legitimate subsequent cast later in the fight.
            if (lastEmission.TryGetValue(call.Id, out var at) && frame.TimeSeconds - at <= .75) continue;
            lastEmission[call.Id] = frame.TimeSeconds;
            result.Add(new(encounter.Id, call.PhaseId, call.Id, call.Text, frame.TimeSeconds));
        }
        previous.Clear();
        foreach (var actor in frame.Actors) previous[actor.EntityId] = actor;
        return result;
    }

    private bool NewCast(ActorSnapshot actor) => !previous.TryGetValue(actor.EntityId, out var old) ||
        actor.ActionId != old.ActionId || actor.BaseId != old.BaseId || actor.ElapsedSeconds + .1f < old.ElapsedSeconds;
}
