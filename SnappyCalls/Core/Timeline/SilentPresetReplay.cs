using SnappyCalls.Core.Presets;

namespace SnappyCalls.Core.Timeline;

/// <summary>Re-evaluates a detached preset against bounded observed history without any transport or game interfaces.</summary>
internal static class SilentPresetReplay
{
    internal static string[] Run(EncounterPreset preset, IReadOnlyList<TimelineEvent> history, bool reliableClock)
    {
        var sorted = history.Where(e => double.IsFinite(e.TimeSincePull) && e.TimeSincePull >= 0)
            .OrderBy(e => e.TimeSincePull).ThenBy(e => e.Sequence).Take(1000).ToArray();
        if (sorted.Length == 0) return ["No observed events available for this fight."];
        var engine = new CustomTimelineEngine();
        var lines = new List<string>();
        var cursor = 0;
        var end = Math.Min(7200, sorted[^1].TimeSincePull + .05);
        for(int tick = 0; tick * .05 <= end; tick++)
        {
            var now = tick * .05;
            var fresh = new List<TimelineEvent>();
            while(cursor < sorted.Length && sorted[cursor].TimeSincePull <= now + .000001) fresh.Add(sorted[cursor++]);
            if(CustomTimelineLifecycle.NeedsPracticeRestart(preset.EncounterId == "umad", engine.PhaseAnchored, fresh)) engine.Reset();
            foreach(var resolved in fresh.Where(e => e.Kind == TimelineEventKind.ResolvedCall))
            {
                var call = PresetResolver.Resolve(preset, resolved.CallId, resolved.Name, now, resolved.SetNumber);
                if(call.Enabled) lines.Add($"{now:F3}s {call.Text}");
            }
            foreach(var call in engine.Evaluate(preset, fresh, now, reliableClock))
                lines.Add($"{now:F3}s {(call.Expected ? "[expected] " : "")}{call.Text}");
            if (lines.Count >= 2048) { lines.Add("Preview output limit reached."); break; }
        }
        return lines.Count == 0 ? ["No enabled rules matched this observed history. Future entries were not simulated beyond the captured window."] : lines.ToArray();
    }
}
