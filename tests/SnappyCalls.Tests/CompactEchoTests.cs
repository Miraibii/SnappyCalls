using System.IO.Compression;
using System.Text.Json;
using SnappyCalls.Core;

internal static class CompactEchoTests
{
    internal static void Run(Action<string, Action> test)
    {
        test("Runtime replay: SnazzyP4 callouts replace raw diagnostic text", () =>
        {
            var result = Replay(Load());
            Check(result.Any(x => x.Text == "[1st] Gaze - Look"));
            Check(result.Any(x => x.Text == "[2nd] Gaze - Look Away"));
            Check(result.Any(x => x.Text == "Tsunami - Donut (STAY)"));
            Check(result.Any(x => x.Text == "Inferno - Twister (MOVE)"));
            Check(result.Any(x => x.Text == "[1st] Lightning - Stack on C and STAND STILL"));
            Check(result.All(x => !x.Text.Contains("visible hint") && !x.Text.StartsWith("Debuff ") && !x.Text.StartsWith("Chaos hint:")));
        });
        test("Runtime replay: early callouts precede actual captured status disappearance", () =>
        {
            var capture = Load(); var result = Replay(capture);
            var stackAt = result.First(x => x.Text == "[1st] Lightning - Stack on C").Time;
            var stillAt = result.First(x => x.Text.EndsWith(" and STAND STILL")).Time;
            var lightningEnd = Disappears(capture, 0x15A8);
            var accelerationEnd = Disappears(capture, 0x15AA);
            Check(lightningEnd - stackAt > 50.8 && lightningEnd - stackAt < 51.1);
            Check(accelerationEnd - stillAt > 35.8 && accelerationEnd - stillAt < 36.2);
        });
        test("Runtime replay: final result emitted at release hint before Mana Release cast", () =>
        {
            var capture = Load(); var result = Replay(capture);
            var final = result.Single(x => x.Text == "[Final] Thunder - FAKE | Blizzard - FAKE");
            var release = capture.Frames.First(f => f.Actors.Any(a => a.BaseId == 18475 && a.ActionId == 0xBAA5));
            var actor = release.Actors.First(a => a.BaseId == 18475);
            Check(final.Time < release.TimeSeconds);
            Check(release.TimeSeconds - final.Time < .15);
            Check(release.TimeSeconds + actor.TotalSeconds - actor.ElapsedSeconds - final.Time > 6.7);
            Check(result.Count(x => x.Text.StartsWith("[Final]")) == 1);
        });
        test("Runtime replay: numbered Kefka, separate charge, no contradictory release hint", () =>
        {
            var result = Replay(Load());
            Check(result.Count(x => x.Text.StartsWith("[Kefka 1]")) == 1);
            Check(result.Count(x => x.Text.StartsWith("[Kefka 2]")) == 1);
            Check(result.Count(x => x.Text.StartsWith("[Kefka 3]")) == 1);
            Check(result.Any(x => x.Text == "[Charge] Thunder - FAKE"));
            Check(result.Any(x => x.Text == "[Charge] Blizzard - REAL"));
            Check(result.Where(x => x.Time > 107 && x.Time < 109 && x.Text != EchoCalloutFormatter.Separator).All(x => x.Text.StartsWith("[Final]")));
        });
        test("Runtime replay: important sections each end in exactly one separator", () =>
        {
            var result = Replay(Load());
            Check(result[0].Text != EchoCalloutFormatter.Separator && result[^1].Text == EchoCalloutFormatter.Separator);
            for (var i = 1; i < result.Count; i++)
                Check(result[i].Text != EchoCalloutFormatter.Separator || result[i - 1].Text != EchoCalloutFormatter.Separator);
            var update = result.Where(x => Math.Abs(x.Time - 39.7218791) < .02).ToArray();
            Check(update.Length == 3 && update[^1].Text == EchoCalloutFormatter.Separator);
            Check(result.Count(x => x.Text == EchoCalloutFormatter.Separator) == 12);
        });
        test("Runtime replay: no timed reminder appears before the short debuffs expire", () =>
        {
            var result = Replay(Load());
            Check(!result.Any(x => x.Time > 70 && x.Time < 75.8));
        });
        test("Independent final cues do not wait for each other", () =>
        {
            var capture = Load();
            var frames = capture.Frames.ToList();
            var index = frames.FindIndex(f => f.TimeSeconds > 107 && f.Lockons.Length == 2);
            var original = frames[index];
            frames[index] = original with { Lockons = original.Lockons.Where(m => m.MarkerId == 678).ToArray() };
            frames.Insert(index + 1, original with { TimeSeconds = original.TimeSeconds + .02,
                Lockons = original.Lockons.Where(m => m.MarkerId == 675).Select(m => m with { TimeSeconds = original.TimeSeconds + .02 }).ToArray() });
            capture.Frames = frames.ToArray();
            var result = Replay(capture);
            Check(result.Any(x => x.Text == "[Final] Thunder - FAKE" && x.Time == original.TimeSeconds));
            Check(result.Any(x => x.Text == "[Final] Blizzard - FAKE" && x.Time > original.TimeSeconds));
        });
        test("Charge status arriving before its visual cue is not treated as final", () =>
        {
            var capture = Load(); var frames = capture.Frames.ToList();
            var index = frames.FindIndex(f => f.TimeSeconds > 96 && f.Lockons.Length == 1);
            var original = frames[index];
            frames.Insert(index, original with { TimeSeconds = original.TimeSeconds - .01, Lockons = [] });
            capture.Frames = frames.ToArray();
            var result = Replay(capture);
            Check(result.Any(x => x.Text == "[Charge] Blizzard - REAL"));
            Check(result.Single(x => x.Text.StartsWith("[Final]")).Time > 107);
        });
        test("Detailed echo retains the complete raw trace", () =>
        {
            var observer = new AnoMechObserver(PlayerRole.Dps); var formatter = new EchoCalloutFormatter(PlayerRole.Dps);
            foreach (var frame in Load().Frames)
            {
                var raw = observer.Observe(frame);
                Check(raw.SequenceEqual(formatter.Format(observer, true)));
            }
        });
        test("Original SnazzyP4 gaze and Chaos wording across all variants", () =>
        {
            var observer = new AnoMechObserver(PlayerRole.Dps); var formatter = new EchoCalloutFormatter(PlayerRole.Dps);
            foreach (var real in new[] { false, true })
            {
                observer.Events.Clear(); observer.Events.Add(new(CalloutKind.Exdeath, "", 0, real));
                Check(formatter.Format(observer)[0] == (real ? "[1st] Gaze - Look Away" : "[1st] Gaze - Look"));
                foreach (var element in new[] { "Inferno", "Tsunami" })
                {
                    observer.Events.Clear(); observer.Events.Add(new(CalloutKind.ChaosResolution, "", Real: real, Element: element));
                    var expected = (element, real) switch
                    {
                        ("Inferno", true) => "Inferno - Twister (MOVE)", ("Inferno", false) => "Inferno - Donut (STAY)",
                        ("Tsunami", true) => "Tsunami - Donut (STAY)", _ => "Tsunami - Twister (MOVE)",
                    };
                    Check(formatter.Format(observer)[0] == expected);
                }
            }
        });
        test("Recording stays compatible and stores output-request timing", () =>
        {
            var capture = Load(); Check(capture.Callouts.Length == 0);
            capture.Callouts = [new(24.845, 24.846, "[1st] Lightning - Stack on C")]; capture.Validate();
            var roundtrip = JsonSerializer.Deserialize<CombatRecording>(JsonSerializer.Serialize(capture))!; roundtrip.Validate();
            Check(roundtrip.Callouts[0].EchoRequestedAtSeconds > roundtrip.Callouts[0].ObservedAtSeconds);
            capture.Callouts = [new(2, 1, "invalid")];
            try { capture.Validate(); } catch (InvalidDataException) { return; }
            throw new InvalidOperationException("Invalid output timing accepted.");
        });
    }

    private static CombatRecording Load()
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "anomech-p4-runtime.json.gz"));
        using var stream = new GZipStream(file, CompressionMode.Decompress);
        var result = JsonSerializer.Deserialize<CombatRecording>(stream)!; result.Validate(); return result;
    }
    private static List<(double Time, string Text)> Replay(CombatRecording capture)
    {
        var role = capture.IsSupport ? PlayerRole.Support : PlayerRole.Dps;
        var observer = new AnoMechObserver(role); var formatter = new EchoCalloutFormatter(role);
        var result = new List<(double, string)>();
        foreach (var frame in capture.Frames)
        {
            observer.Observe(frame);
            result.AddRange(formatter.Format(observer).Select(s => (frame.TimeSeconds, s)));
        }
        Check(observer.State.Fault == null);
        return result;
    }
    private static double Disappears(CombatRecording capture, uint status)
    {
        var seen = false;
        foreach (var frame in capture.Frames)
        {
            var has = frame.LocalStatuses.Any(s => s.StatusId == status);
            if (seen && !has) return frame.TimeSeconds;
            seen |= has;
        }
        throw new InvalidDataException("Status disappearance missing from fixture.");
    }
    private static void Check(bool condition) { if (!condition) throw new InvalidOperationException("Compact Echo assertion failed."); }
}
