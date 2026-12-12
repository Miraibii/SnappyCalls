namespace SnappyCalls.Core.Timeline;

/// <summary>Recognizes an explicit new AnoMech exercise without treating repeated generic boss casts as new pulls.</summary>
internal static class CustomTimelineLifecycle
{
    internal static bool NeedsPracticeRestart(bool practice, bool phaseAnchored, IReadOnlyList<TimelineEvent> fresh)
        => practice && phaseAnchored && fresh.Any(e => e.Kind == TimelineEventKind.CastStart &&
            e.Id == AnoMechP4Ids.Opener && e.SourceBaseId == AnoMechP4Ids.Kefka && !e.ObservedLate);
}
