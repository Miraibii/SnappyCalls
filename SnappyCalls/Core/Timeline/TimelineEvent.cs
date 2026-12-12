namespace SnappyCalls.Core.Timeline;

/// <summary>Supported observation domains. Numeric IDs from different domains are never interchangeable.</summary>
internal enum TimelineEventKind { CastStart, StatusGain, Marker, ResolvedCall }

/// <summary>A value-only observed event. Times are seconds relative to the collector's current pull origin.</summary>
/// <remarks>Source is the observed caster, marker target or status holder. Names describe actions/statuses, never players.</remarks>
internal sealed record TimelineEvent(long Sequence, double TimeSincePull, double TimeSincePhase, string PhaseId,
    TimelineEventKind Kind, uint Id, string Name, uint SourceBaseId, uint SourceEntityId, ushort? Param,
    float CastDuration, int Occurrence, bool ObservedLate = false, string CallId = "", uint? RawId = null, bool RawOnly = false, int SetNumber = 0);

/// <summary>An explicitly configured future expectation, not an observed or guaranteed boss action.</summary>
internal sealed record ExpectedTimelineEntry(string RuleId, string PhaseId, string Label, string Text,
    double AtSeconds, double DueAtPullSeconds, bool IsCurrentPhase);

/// <summary>A custom instruction ready for runtime output checks. Does not send or execute anything.</summary>
internal sealed record CustomTimelineCall(string RuleId, string PhaseId, string Text,
    Presets.PresetOutput Output, double ObservedAtSeconds, double DueAtSeconds, bool Expected);
