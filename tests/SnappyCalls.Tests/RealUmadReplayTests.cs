using System.IO.Compression;
using System.Text.Json;
using SnappyCalls.Core;

internal static class RealUmadReplayTests
{
    internal static void Run(Action<string, Action> test)
    {
        test("Real UMAD: three recorded P4 windows produce six distinct correct cue-based instructions each", () =>
        {
            string[][] expected =
            [
                ["[1st] Gaze - Look", "Inferno - AOE (MOVE)", "[2nd] Gaze - Look", "Tsunami - Donut (STAY)", "Thunder - REAL", "Ice - REAL"],
                ["[1st] Gaze - Look", "Inferno - Donut (STAY)", "[2nd] Gaze - Look Away", "Tsunami - Donut (STAY)", "Thunder - FAKE", "Ice - FAKE"],
                ["[1st] Gaze - Look Away", "Tsunami - AOE (MOVE)", "[2nd] Gaze - Look Away", "Inferno - Donut (STAY)", "Thunder - FAKE", "Ice - FAKE"],
            ];
            for (int run = 1; run <= 3; run++)
            {
                var capture = Load(run); capture.Validate(); var solver = new RaidCalloutSolver();
                var calls = capture.Frames.SelectMany(solver.Observe).ToArray();
                Check(solver.Fault == null && calls.Select(c => c.Key).Distinct().Count() == 6);
                Check(calls.Select(c => c.Text).SequenceEqual(expected[run-1]));
                Check(capture.CaptureMode == "ImportedBossMod");
            }
        });
        test("Real UMAD: two completed final resolutions independently corroborate both element answers", () =>
        {
            foreach(var run in new[] { 1, 3 })
            {
                using var evidence = Evidence(run);
                var resolutions = evidence.RootElement.GetProperty("evidence").EnumerateArray()
                    .Where(e => e.GetProperty("Kind").GetString() == "CST!" && e.GetProperty("TimeSeconds").GetDouble() > 110)
                    .Select(e => e.GetProperty("ActionId").GetUInt32()).ToHashSet();
                Check(run == 1 ? resolutions.Contains(0xBA9F) && resolutions.Contains(0xBA98)
                    : resolutions.Contains(0xBAA1) && resolutions.Contains(0xBA9E));
                Check(run == 1 ? !resolutions.Contains(0xBAA1) && !resolutions.Contains(0xBA9E)
                    : !resolutions.Contains(0xBA9F) && !resolutions.Contains(0xBA98));
            }
        });
        test("Real UMAD: recorded gaze and Chaos damage variants agree with all four early instructions", () =>
        {
            foreach(var run in new[] { 1, 3 })
            {
                using var evidence = Evidence(run); var entries = evidence.RootElement.GetProperty("evidence").EnumerateArray().ToArray();
                var solver = new RaidCalloutSolver(); var calls = Load(run).Frames.SelectMany(solver.Observe).ToArray();
                foreach(var call in calls.Where(c => c.Key is "gaze:0" or "gaze:1" or "inferno" or "tsunami"))
                {
                    uint id = call.Key switch
                    {
                        "gaze:0" or "gaze:1" => call.Text.EndsWith("Look Away") ? 0xBB16u : 0xBB17u,
                        "inferno" => call.Text.Contains("AOE") ? 0xBB22u : 0xBB23u,
                        _ => call.Text.Contains("Donut") ? 0xBB24u : 0xBB25u,
                    };
                    var lower = call.Key == "gaze:1" ? 100 : call.Key == "gaze:0" ? 70 : 80;
                    Check(entries.Any(e => e.GetProperty("Kind").GetString() == "CST!" &&
                        e.GetProperty("ActionId").GetUInt32() == id && e.GetProperty("TimeSeconds").GetDouble() > lower));
                }
            }
        });
        test("Real UMAD: simulated Party queue has six unique requests with final lead after pacing", () =>
        {
            for(int run = 1; run <= 3; run++)
            {
                var capture = Load(run); var solver = new RaidCalloutSolver(); var outbox = new RaidChatOutbox();
                var sent = new List<(double At, QueuedRaidMessage Message)>();
                foreach(var frame in capture.Frames)
                {
                    outbox.Enqueue(solver.Observe(frame), false);
                    if(outbox.Take(frame.TimeSeconds) is { } message) sent.Add((frame.TimeSeconds, message));
                }
                Check(sent.Count == 6 && sent.Select(s => s.Message.Key).Distinct().Count() == 6);
                var frameAtRelease = capture.Frames.First(f => f.Actors.Any(a => a.ActionId == 0xBAA5));
                var release = frameAtRelease.Actors.First(a => a.ActionId == 0xBAA5);
                var end = frameAtRelease.TimeSeconds + release.TotalSeconds - release.ElapsedSeconds;
                Check(end - sent.Single(s => s.Message.Key == "thunder").At > 6.6);
                Check(end - sent.Single(s => s.Message.Key == "ice").At > 5.4);
                Check(sent.All(s => s.At - s.Message.ObservedAtSeconds < 1.21));
                Check(sent.Select(s => s.Message.Text).SequenceEqual(capture.Callouts.Select(c => c.Text)));
            }
        });
        test("Real UMAD: actual baseline marker stays identity and the early-wipe run is not mislabeled as hit-confirmed", () =>
        {
            for(int run = 1; run <= 3; run++)
            {
                using var evidence = Evidence(run); var root = evidence.RootElement;
                Check(root.GetProperty("baselineMarker").GetUInt32() == 218 && root.GetProperty("baselineWasPlayer").GetBoolean());
                Check(root.GetProperty("offset").GetInt64() == 0 && root.GetProperty("observedPullToP4Seconds").GetDouble() > 700);
            }
            using var incomplete = Evidence(2);
            Check(!incomplete.RootElement.GetProperty("evidence").EnumerateArray().Any(e =>
                e.GetProperty("Kind").GetString() == "CST!" && e.GetProperty("TimeSeconds").GetDouble() > 110));
        });
        test("Real UMAD: duplicated frames never duplicate the six instructions", () =>
        {
            foreach(var run in new[] { 1, 3 })
            {
                var solver = new RaidCalloutSolver();
                var calls = Load(run).Frames.SelectMany(f => new[] { f, f }).SelectMany(solver.Observe).ToArray();
                Check(calls.Length == 6 && calls.Select(c => c.Key).Distinct().Count() == 6);
            }
        });
    }

    private static CombatRecording Load(int run)
    {
        using var stream = new GZipStream(File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"umad-real-p4-{run}.json.gz")), CompressionMode.Decompress);
        return JsonSerializer.Deserialize<CombatRecording>(stream)!;
    }
    private static JsonDocument Evidence(int run) => JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"umad-real-p4-{run}-evidence.json")));
    private static void Check(bool value) { if(!value) throw new InvalidOperationException("Real UMAD replay assertion failed."); }
}
