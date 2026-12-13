using SnappyCalls.Core.Timeline;

namespace SnappyCalls.Core.Presets;

// Copies an observed event into an editable rule. It never saves or activates a preset.
internal static class PresetEventBinding
{
    internal static bool CanBind(TimelineEvent observed) => !observed.RawOnly && (observed.Kind switch
    {
        TimelineEventKind.CastStart => observed.Id != 0 && observed.SourceBaseId != 0,
        TimelineEventKind.StatusGain or TimelineEventKind.Marker => observed.Id != 0,
        TimelineEventKind.ResolvedCall => !string.IsNullOrWhiteSpace(observed.CallId),
        _ => false,
    });

    internal static bool TryApply(PresetRule rule, TimelineEvent observed)
    {
        if (!CanBind(observed)) return false;
        rule.Trigger = observed.Kind switch
        {
            TimelineEventKind.CastStart => PresetTriggerKind.CastStart,
            TimelineEventKind.StatusGain => PresetTriggerKind.StatusGain,
            TimelineEventKind.Marker => PresetTriggerKind.Marker,
            _ => PresetTriggerKind.ResolvedCall,
        };
        rule.Label = observed.Name;
        rule.SourceBaseId = observed.SourceBaseId;
        rule.ActionId = observed.Kind == TimelineEventKind.CastStart ? observed.Id : 0;
        rule.StatusId = observed.Kind == TimelineEventKind.StatusGain ? observed.Id : 0;
        rule.StatusParam = observed.Kind == TimelineEventKind.StatusGain ? observed.Param : null;
        rule.MarkerId = observed.Kind == TimelineEventKind.Marker ? observed.Id : 0;
        rule.ResolvedCallId = observed.Kind == TimelineEventKind.ResolvedCall ? observed.CallId : "";
        rule.ExpectedResult = observed.Kind == TimelineEventKind.ResolvedCall ? observed.Name : null;
        rule.AtSeconds = rule.OffsetSeconds = 0;
        return true;
    }
}
