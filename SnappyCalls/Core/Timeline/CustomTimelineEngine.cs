using SnappyCalls.Core.Presets;

namespace SnappyCalls.Core.Timeline;

/// <summary>Evaluates data-only observed and expected-time rules. Transport remains exclusively owned by live runtime.</summary>
internal sealed class CustomTimelineEngine
{
    private sealed record Pending(string RuleId, string PhaseId, int Epoch, string DefaultText,
        double ObservedAt, double DueAt, bool Expected);
    private readonly List<Pending> pending = [];
    private readonly HashSet<(int Epoch, string Rule)> timedSeen = [];
    private readonly Dictionary<string, long> seenSequence = [];
    private readonly Dictionary<string, double> lastMatchedAt = [];
    private string? presetId;
    private int epoch;
    private bool phaseEstablished;
    private bool initialized;
    private long anchorSequence;
    private double lastNow;

    internal string CurrentPhaseId { get; private set; } = "";
    internal double PhaseStartedAt { get; private set; }
    internal bool PhaseAnchored => phaseEstablished;
    internal string? Issue { get; private set; }

    /// <summary>Clears scheduled instructions and phase/occurrence state. Call on pull, scope or preset changes.</summary>
    internal void Reset()
    {
        pending.Clear(); timedSeen.Clear(); seenSequence.Clear(); lastMatchedAt.Clear();
        presetId = null; epoch = 0; phaseEstablished = initialized = false; anchorSequence = 0;
        lastNow = 0; CurrentPhaseId = ""; PhaseStartedAt = 0; Issue = null;
    }

    /// <summary>Alias for Evaluate, using seconds relative to the collector pull origin.</summary>
    internal List<CustomTimelineCall> Observe(EncounterPreset preset, IReadOnlyList<TimelineEvent> events, double now, bool clockReliable = true)
        => Evaluate(preset, events, now, clockReliable);

    /// <summary>
    /// Advances anchors even when muted and emits custom event/timer instructions once per occurrence.
    /// ResolvedCall rules are intentionally handled by PresetResolver, preserving existing solver semantics.
    /// </summary>
    internal List<CustomTimelineCall> Evaluate(EncounterPreset preset, IReadOnlyList<TimelineEvent> events, double now, bool clockReliable = true)
    {
        var result = new List<CustomTimelineCall>();
        if (!double.IsFinite(now) || now < 0 || preset.Phases.Count == 0) { Issue = "Invalid custom timeline clock or phase list."; return result; }
        if (presetId != preset.Id)
        {
            Reset(); presetId = preset.Id; initialized = true; lastNow = now - .000001;
            var first = preset.Phases[0]; CurrentPhaseId = first.Id;
            phaseEstablished = first.StartActionId == 0 && clockReliable;
        }
        if (!initialized || now < lastNow)
        { pending.Clear(); Issue = "Custom timeline clock moved backwards; reset before another pull."; initialized = false; return result; }

        foreach (var item in events.OrderBy(e => e.Sequence))
        {
            if (item.ObservedLate || item.RawOnly || item.TimeSincePull > now + .01 || now - item.TimeSincePull > .75) continue;
            if (item.Kind == TimelineEventKind.CastStart && item.Sequence > anchorSequence)
            {
                var anchor = preset.Phases.FirstOrDefault(p => p.StartActionId != 0 && p.StartActionId == item.Id && p.SourceBaseId == item.SourceBaseId);
                if (anchor != null && (anchor.Id != CurrentPhaseId || !phaseEstablished))
                {
                    CurrentPhaseId = anchor.Id; PhaseStartedAt = item.TimeSincePull; phaseEstablished = true;
                    epoch++; pending.Clear(); lastMatchedAt.Clear();
                }
                anchorSequence = item.Sequence;
            }
            if (!phaseEstablished || item.TimeSincePull + .001 < PhaseStartedAt) continue;
            var phase = preset.Phases.FirstOrDefault(p => p.Id == CurrentPhaseId);
            foreach (var rule in preset.Rules.Where(r => r.Trigger is not (PresetTriggerKind.ResolvedCall or PresetTriggerKind.Timeline) && r.PhaseId == CurrentPhaseId))
            {
                if (!Matches(rule, item) || seenSequence.GetValueOrDefault(rule.Id) >= item.Sequence) continue;
                seenSequence[rule.Id] = item.Sequence;
                // Multiple helper/eye sources may report the same mechanic onset. A later real recast remains eligible.
                if (lastMatchedAt.TryGetValue(rule.Id, out var previous) && item.TimeSincePull - previous <= .75) continue;
                lastMatchedAt[rule.Id] = item.TimeSincePull;
                if (!rule.Enabled || phase?.Enabled != true) continue;
                Queue(new(rule.Id, rule.PhaseId, epoch, item.Name, item.TimeSincePull,
                    item.TimeSincePull + rule.OffsetSeconds, false));
            }
        }

        var current = preset.Phases.FirstOrDefault(p => p.Id == CurrentPhaseId);
        if (phaseEstablished)
        foreach (var rule in preset.Rules.Where(r => r.Trigger == PresetTriggerKind.Timeline && r.PhaseId == CurrentPhaseId))
        {
            var key = (epoch, rule.Id);
            if (timedSeen.Contains(key)) continue;
            var due = PhaseStartedAt + rule.AtSeconds + rule.OffsetSeconds;
            if (due > now) continue;
            timedSeen.Add(key);
            // Do not catch up old instructions after enabling/editing a profile or observing a long update gap.
            if (due < lastNow - .001 || now - due > .75 || !rule.Enabled || current?.Enabled != true) continue;
            Queue(new(rule.Id, rule.PhaseId, epoch, rule.Label, due, due, true));
        }

        foreach (var scheduled in pending.Where(p => p.DueAt <= now).OrderBy(p => p.DueAt).ToArray())
        {
            pending.Remove(scheduled);
            if (scheduled.Epoch != epoch || scheduled.PhaseId != CurrentPhaseId || now - scheduled.DueAt > .75) continue;
            var rule = preset.Rules.FirstOrDefault(r => r.Id == scheduled.RuleId);
            if (rule?.Enabled != true || current?.Enabled != true) continue;
            var text = PresetResolver.RenderRule(preset, rule, scheduled.DefaultText);
            if (text == null) { Issue = "Custom message failed text validation; instruction omitted."; continue; }
            result.Add(new(rule.Id, rule.PhaseId, text, rule.Output, scheduled.ObservedAt, scheduled.DueAt, scheduled.Expected));
        }
        lastNow = now;
        return result;

        void Queue(Pending scheduled)
        {
            if (!double.IsFinite(scheduled.DueAt) || scheduled.DueAt < scheduled.ObservedAt && !scheduled.Expected)
            { Issue = "Invalid custom rule delay; instruction omitted."; return; }
            if (pending.Count >= 256) { Issue = "Custom instruction queue limit reached; extra instructions omitted."; return; }
            pending.Add(scheduled);
        }
    }

    /// <summary>Returns configured expectations. Unknown future phases have no absolute pull due time.</summary>
    internal List<ExpectedTimelineEntry> Upcoming(EncounterPreset preset, double now)
    {
        return preset.Rules.Where(r => r.Trigger == PresetTriggerKind.Timeline && r.Enabled && preset.Phases.Any(p => p.Id == r.PhaseId && p.Enabled))
            .Select(rule =>
            {
                var active = phaseEstablished && rule.PhaseId == CurrentPhaseId;
                var due = active ? PhaseStartedAt + rule.AtSeconds + rule.OffsetSeconds : double.NaN;
                return new ExpectedTimelineEntry(rule.Id, rule.PhaseId, rule.Label,
                    PresetResolver.RenderRule(preset, rule, rule.Label) ?? rule.Label, rule.AtSeconds + rule.OffsetSeconds, due, active);
            })
            .Where(item => !item.IsCurrentPhase || item.DueAtPullSeconds >= now && !timedSeen.Contains((epoch, item.RuleId)))
            .OrderBy(item => item.IsCurrentPhase ? 0 : 1).ThenBy(item => item.IsCurrentPhase ? item.DueAtPullSeconds : item.AtSeconds)
            .Take(256).ToList();
    }

    private static bool Matches(PresetRule rule, TimelineEvent item)
    {
        if (rule.SourceBaseId != 0 && rule.SourceBaseId != item.SourceBaseId) return false;
        return rule.Trigger switch
        {
            PresetTriggerKind.CastStart => item.Kind == TimelineEventKind.CastStart && item.Id == rule.ActionId,
            PresetTriggerKind.StatusGain => item.Kind == TimelineEventKind.StatusGain && item.Id == rule.StatusId && (!rule.StatusParam.HasValue || item.Param == rule.StatusParam),
            PresetTriggerKind.Marker => item.Kind == TimelineEventKind.Marker && item.Id == rule.MarkerId,
            _ => false,
        };
    }
}
