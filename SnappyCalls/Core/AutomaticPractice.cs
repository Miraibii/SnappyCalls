namespace SnappyCalls.Core;

internal sealed record PracticeTarget(string EncounterId, uint Territory, bool LimitCut = false)
{
    internal string Key => LimitCut ? "umad/p3-lc" : EncounterId;
}

// AnoMech d3a0bdf: ScenarioSession emits this local SystemMessage before the run.
// BattleCharas reserves 0x4000FE00 + slot for simulated NPCs; older CreateCharacter
// versions use 0xE00000xx. These are additional evidence, never a server-duty bypass.
internal static class AutomaticPractice
{
    internal static bool IsSimulated(uint entity) => entity is >= 0x4000FE00 and < 0x40010000
        or > 0xE0000000 and < 0xE0000100;

    internal static PracticeTarget? ParseStart(string text)
    {
        const string prefix = "[AnoMech] Starting: ";
        if (!text.StartsWith(prefix, StringComparison.Ordinal) || text.Length > 300) return null;
        var title = text[prefix.Length..];
        var split = title.Split(" — ", 2, StringSplitOptions.None);
        if (split.Length != 2) return null;
        var encounter = UltimateCatalog.Encounters.FirstOrDefault(e => e.Name == split[0] || e.Name.StartsWith(split[0] + " (", StringComparison.Ordinal));
        // UMAD's user-facing name in the catalog may include the difficulty suffix.
        if (split[0] == "Dancing Mad")
        {
            if (split[1].StartsWith("P4 Kefka Says", StringComparison.Ordinal)) return new("umad", 1363);
            if (split[1].StartsWith("P3 Limit Cut", StringComparison.Ordinal)) return new("umad", 1363, true);
            return null;
        }
        return encounter?.Kind == UltimateModuleKind.CastPack ? new(encounter.Id, encounter.Territory) : null;
    }

    internal static PracticeTarget? Detect(CombatSnapshot frame)
    {
        var actors = frame.Actors.Where(a => IsSimulated(a.EntityId)).ToArray();
        if (actors.Any(a => a.BaseId == UmadLimitCutIds.Boss && a.Statuses.Any(s =>
                s.StatusId == UmadLimitCutIds.ContextStatus && s.Param == UmadLimitCutIds.ContextParam)))
            return new("umad", 1363, true);
        if (actors.Any(a => AnoMechP4Ids.IsBoss(a.BaseId))) return new("umad", 1363);
        var packs = UltimateCatalog.Encounters.Where(e => e.Kind == UltimateModuleKind.CastPack &&
            actors.Any(a => e.Calls.Any(c => c.ActorBaseIds.Contains(a.BaseId)))).ToArray();
        if (packs.Length > 1)
            packs = packs.Where(e => actors.Any(a => e.Calls.Any(c => c.ActorBaseIds.Contains(a.BaseId) && c.ActionIds.Contains(a.ActionId)))).ToArray();
        return packs.Length == 1 ? new(packs[0].Id, packs[0].Territory) : null;
    }

    internal static bool HasContext(PracticeTarget target, CombatSnapshot frame) => target.LimitCut
        ? frame.Actors.Any(a => a.BaseId == UmadLimitCutIds.Boss && a.Statuses.Any(s => s.StatusId == UmadLimitCutIds.ContextStatus && s.Param == UmadLimitCutIds.ContextParam))
        : target.EncounterId == "umad" ? frame.Actors.Any(a => AnoMechP4Ids.IsBoss(a.BaseId))
        : UltimateCatalog.Find(target.EncounterId) is { } e && frame.Actors.Any(a => e.Calls.Any(c => c.ActorBaseIds.Contains(a.BaseId)));
}

// Pure lifecycle: loss of evidence expires ownership; each announcement is a new pull,
// including auto-restarts with the same actors and an unchanged client combat flag.
internal sealed class AutomaticPracticeLifecycle
{
    internal PracticeTarget? Target { get; private set; }
    internal int Generation { get; private set; }
    internal bool UnsupportedScenario { get; private set; }
    private double lastEvidence;
    private bool seenActors;

    internal void Reset() { Target = null; seenActors = false; UnsupportedScenario = false; Generation++; }
    internal void Start(PracticeTarget? target, double now)
    { Target = target; lastEvidence = now; seenActors = false; UnsupportedScenario = target == null; Generation++; }

    internal PracticeTarget? Observe(CombatSnapshot frame, bool allowed)
    {
        if (!allowed) { if (Target != null || UnsupportedScenario) Reset(); return null; }
        // An explicitly unknown exercise must not reuse a previous scene's lingering bosses.
        if (UnsupportedScenario) return null;
        var detected = AutomaticPractice.Detect(frame);
        if (detected != null && (Target == null || detected.Key != Target.Key && !AutomaticPractice.HasContext(Target, frame)))
            Start(detected, frame.TimeSeconds);
        if (Target == null) return null;
        if (AutomaticPractice.HasContext(Target, frame)) { seenActors = true; lastEvidence = frame.TimeSeconds; }
        else if ((Target.LimitCut && seenActors) || frame.TimeSeconds < lastEvidence || frame.TimeSeconds - lastEvidence > (seenActors ? 1 : 15)) Reset();
        return Target;
    }
}
