namespace SnappyCalls.Core;

internal enum CalloutKind { Opener, Exdeath, ChaosTruth, ChaosResolution, KefkaHint, FinalResolution, Debuff, SetInstruction, UniformBombs, Warning }
internal enum KefkaHintPhase { Mystery, Charge, Release }
internal sealed record CalloutEvent(CalloutKind Kind, string Text, int Set = -1, bool? Real = null,
    string? Element = null, KefkaHintPhase Phase = KefkaHintPhase.Mystery, double SourceTimeSeconds = 0);

// Text follows SnazzyP4 TextLabels.Entries and AnnouncementData.DefaultMessage (inspected 2.0.0.0).
// Prefixes identify repeated Kefka tells; no timers, delayed reminders or artificial batching are introduced.
internal sealed class EchoCalloutFormatter(PlayerRole role)
{
    private int mysteryIndex;
    private double lastMysteryAt = double.NegativeInfinity;
    internal const string Separator = "--------------";

    internal List<string> Format(AnoMechObserver observer, bool detailed = false)
    {
        if (detailed) return observer.Events.Select(e => e.Text).ToList();
        var result = new List<string>();
        var events = observer.Events;
        if (events.Any(e => e.Kind == CalloutKind.Opener)) { mysteryIndex = 0; lastMysteryAt = double.NegativeInfinity; }
        foreach (var e in events.Where(e => e.Kind == CalloutKind.Exdeath && e.Set >= 0))
            Section([$"[{(e.Set == 0 ? "1st" : "2nd")}] Gaze - {(e.Real == true ? "Look Away" : "Look")}"]);
        foreach (var e in events.Where(e => e.Kind == CalloutKind.UniformBombs)) Section([e.Text]);
        foreach (var e in events.Where(e => e.Kind == CalloutKind.ChaosResolution))
        {
            var twister = e.Element == "Inferno" ? e.Real == true : e.Real == false;
            Section([$"{e.Element} - {(twister ? "Twister (MOVE)" : "Donut (STAY)")}"]);
        }
        foreach (var group in events.Where(e => e.Kind == CalloutKind.KefkaHint && e.Phase != KefkaHintPhase.Release).GroupBy(e => e.Phase))
        {
            string prefix;
            if (group.Key == KefkaHintPhase.Mystery)
            {
                var at = group.Min(e => e.SourceTimeSeconds);
                if (Math.Abs(at - lastMysteryAt) > .25) mysteryIndex++;
                lastMysteryAt = at;
                prefix = $"[Kefka {mysteryIndex}] ";
            }
            else prefix = "[Charge] ";
            Section([prefix + string.Join(" | ", group.OrderBy(e => e.Element == "Thunder" ? 0 : 1).Select(e => $"{e.Element} - {(e.Real == true ? "REAL" : "FAKE")}"))]);
        }
        var final = events.Where(e => e.Kind == CalloutKind.FinalResolution).OrderBy(e => e.Element == "Thunder" ? 0 : 1).ToArray();
        if (final.Length > 0) Section(["[Final] " + string.Join(" | ", final.Select(e => $"{e.Element} - {(e.Real == true ? "REAL" : "FAKE")}"))]);
        var sets = new List<string>();
        foreach (var set in events.Where(e => e.Kind == CalloutKind.SetInstruction).Select(e => e.Set).Distinct().Order())
        {
            var lines = observer.State.SetLines(set, role);
            var body = lines.FirstOrDefault(l => l.Key.EndsWith(":body"));
            var movement = lines.FirstOrDefault(l => l.Key.EndsWith(":move"));
            var text = body == null ? movement?.Text : (body.Debuff.HasValue ? body.Debuff + " - " : "") + body.Text;
            if (body != null && movement != null) text += " and " + movement.Text;
            if (text != null) sets.Add($"[{(set == 0 ? "1st" : "2nd")}] {text}");
        }
        Section(sets);
        foreach (var e in events.Where(e => e.Kind == CalloutKind.Warning)) Section([e.Text]);
        return result;

        void Section(IEnumerable<string> lines)
        {
            var block = lines.ToArray();
            if (block.Length == 0) return;
            result.AddRange(block);
            result.Add(Separator);
        }
    }
}
