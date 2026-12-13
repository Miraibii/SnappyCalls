using System.IO.Compression;
using System.Text.Json;
using SnappyCalls;
using SnappyCalls.Core;
using SnappyCalls.Core.Presets;

internal static class RealLimitCutTests
{
    internal static void Run(Action<string, Action> test)
    {
        test("Real LC Party: all eight numbered lines and separator survive shared pacing with over three seconds lead", () =>
        {
            for (var run = 1; run <= 3; run++)
            {
                var data = Load(run); var party = Party(data); var observer = Started(data);
                var queue = new RaidChatOutbox(10); var sent = new List<(double At, QueuedRaidMessage Message)>();
                double? first = null;
                foreach (var frame in data.Frames)
                {
                    var calls = observer.Observe(Snapshot(frame), frame.Clones, party, true, true, true);
                    if (calls.Length > 0) first = frame.TimeSeconds;
                    queue.Enqueue(calls.Select(c => new RaidCallout("lc:" + c.Number, c.MacroText, frame.TimeSeconds, PresetOutput.Party)), true);
                    // Simulate another source having just consumed the shared native slot.
                    if (first.HasValue && frame.TimeSeconds >= first.Value + 1 && queue.Take(frame.TimeSeconds) is { } message)
                        sent.Add((frame.TimeSeconds, message));
                }
                // The captured position window ends at 17.1s, before the final queue slots.
                // Continue only the transport clock with synthetic idle ticks (no new game evidence).
                for (var now = data.Frames[^1].TimeSeconds + .05; now < data.Frames[^1].TimeSeconds + 8; now += .05)
                    if (queue.Take(now) is { } message) sent.Add((now, message));
                Check(sent.Count == 9 && sent.Count(s => s.Message.Key.StartsWith("lc:")) == 8);
                Check(sent.Select(s => s.Message.Text).Distinct().Count() == 9);
                Check(sent.All(s => s.Message.Output == PresetOutput.Party && PresetOutputPolicy.ChatCommand(s.Message.Output, s.Message.Text).StartsWith("/p ")));
                for (var i = 1; i < sent.Count; i++) Check(sent[i].At - sent[i - 1].At >= 1.099);
                using var evidence = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"lc-real-position-{run}-evidence.json")));
                Check(evidence.RootElement.GetProperty("FirstFinalAtSeconds").GetDouble() - sent.Last(s => s.Message.Key.Length > 0).At > 3);
            }
        });
        test("Real LC Party: stale batches expire and a reset clears all nine queued lines", () =>
        {
            var queue = new RaidChatOutbox(10);
            var calls = LimitCutObserver.Assign(45, true).Select(c => new RaidCallout("lc:" + c.Number, $"{c.Number} -> {c.WaymarkPair}", 1, PresetOutput.Party));
            queue.Enqueue(calls, true); Check(queue.Count == 9); Check(queue.Take(11.1) == null && queue.Count == 0);
            queue.Enqueue(calls, true); queue.Clear(); Check(queue.Take(2) == null && queue.Count == 0);
            var ordinary = new RaidChatOutbox(); ordinary.Enqueue(calls, false); Check(ordinary.Take(4.1) == null);
        });
        test("Real LC Party: roster loss or disablement cancels delivery after the assignments were computed", () =>
        {
            var data = Load(1); var party = Party(data); var observer = Started(data); LimitCutFrame? issued = null;
            foreach (var frame in data.Frames)
                if (observer.Observe(Snapshot(frame), frame.Clones, party, true, true, true).Length > 0) { issued = frame; break; }
            Check(issued != null && observer.CanDeliver);
            var next = issued! with { TimeSeconds = issued!.TimeSeconds + .05, Markers = [] };
            observer.Observe(Snapshot(next), next.Clones, party.Take(7).ToHashSet(), true, true, true); Check(!observer.CanDeliver);
            observer.Observe(Snapshot(next), next.Clones, party, true, true, false); Check(!observer.CanDeliver);
        });
        test("Real LC: three recorded position windows keep eight unique assignments with calibrated server markers", () =>
        {
            for (var run = 1; run <= 3; run++) foreach (var offset in new uint[] { 0, 128, 8192 })
            {
                var data = Load(run); var party = Party(data); var observer = Started(data);
                var calibration = new HeadmarkerCalibration();
                calibration.Normalize([new(0, party.First(), UmadDutyIds.FirstPullHeadmarker + offset)], true, party);
                var calls = new List<LimitCutAssignment>(); double emitted = -1;
                foreach (var frame in data.Frames)
                {
                    var raw = frame.Markers.Select(m => m with { MarkerId = m.MarkerId + offset }).ToArray();
                    var normalized = calibration.Normalize(raw, true, party);
                    var result = observer.Observe(Snapshot(frame, normalized), frame.Clones, party, calibration.Ready, true, true);
                    if (result.Length > 0) emitted = frame.TimeSeconds;
                    calls.AddRange(result);
                }
                Check(calls.Count == 8 && calls.Select(c => c.Number).Distinct().Count() == 8);
                using var evidence = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"lc-real-position-{run}-evidence.json")));
                Check(calls.Select(c => $"{c.Number} -> {c.WaymarkPair}").SequenceEqual(evidence.RootElement.GetProperty("Expected").EnumerateArray().Select(e => e.GetString())));
                Check(evidence.RootElement.GetProperty("FirstFinalAtSeconds").GetDouble() - emitted > 12);
            }
        });
        test("Real LC: missing calibration, marker loss, seven players or disabled module never emits", () =>
        {
            var data = Load(1); var party = Party(data);
            for (var failure = 0; failure < 4; failure++)
            {
                var observer = Started(data); var roster = failure == 2 ? party.Take(7).ToHashSet() : party;
                Check(data.Frames.SelectMany(f => observer.Observe(Snapshot(f), f.Clones, roster, failure != 0, failure != 1, failure != 3)).Count() == 0);
            }
        });
        test("Real LC: numbered NPC or foreign player owner is rejected even with eight distinct numbers", () =>
        {
            var data = Load(1); var party = Party(data); var observer = Started(data);
            Check(data.Frames.SelectMany(f => observer.Observe(Snapshot(f, f.Markers.Select(m => m with { EntityId = m.EntityId + 100000 }).ToArray()), f.Clones, party, true, true, true)).Count() == 0);
        });
        test("Real LC: loading in P3 without seeing its fresh phase cast cannot infer synchronization", () =>
        {
            var data = Load(1); var observer = new RealLimitCutObserver(); var party = Party(data);
            Check(data.Frames.SelectMany(f => observer.Observe(Snapshot(f), f.Clones, party, true, true, true)).Count() == 0);
        });
        test("Real LC: leaving combat or territory and P4 opener stop the P3 observer", () =>
        {
            var data = Load(1); var party = Party(data);
            for (var kind = 0; kind < 3; kind++)
            {
                var observer = Started(data); var first = Snapshot(data.Frames[0]);
                var stop = kind == 0 ? first with { InCombat = false } : kind == 1 ? first with { Territory = 177 }
                    : first with { Actors = [new(999, AnoMechP4Ids.Kefka, AnoMechP4Ids.Opener, 0, 4, [])] };
                observer.Observe(stop, [], party, true, true, true);
                Check(data.Frames.SelectMany(f => observer.Observe(Snapshot(f), f.Clones, party, true, true, true)).Count() == 0);
            }
        });
        test("Real LC: a new pull reset re-arms, but replaying frames in the same pull never duplicates calls", () =>
        {
            var data = Load(3); var party = Party(data); var observer = Started(data);
            foreach (var reset in new[] { false, true })
            {
                if (reset) { observer.Reset(); Start(observer, data); }
                Check(data.Frames.SelectMany(f => observer.Observe(Snapshot(f), f.Clones, party, true, true, true)).Count() == 8);
                Check(data.Frames.SelectMany(f => observer.Observe(Snapshot(f), f.Clones, party, true, true, true)).Count() == 0);
            }
        });
    }
    private static HashSet<uint> Party(LimitCutRecording data) => data.Frames.SelectMany(f => f.Markers).Select(m => m.EntityId).ToHashSet();
    private static RealLimitCutObserver Started(LimitCutRecording data) { var result = new RealLimitCutObserver(); Start(result, data); return result; }
    private static void Start(RealLimitCutObserver observer, LimitCutRecording data)
    {
        var first = data.Frames[0];
        var frame = Snapshot(first) with { Actors = [new(999, UmadLimitCutIds.Boss, UmadLimitCutIds.PhaseStart, .01f, 2.7f, [])] };
        observer.Observe(frame, [], Party(data), true, true, true);
    }
    private static CombatSnapshot Snapshot(LimitCutFrame frame, LockonObservation[]? markers = null) => new(frame.TimeSeconds, 1363, true, frame.LocalPlayerId,
        [new(999, UmadLimitCutIds.Boss, 0, 0, 0, [])], [], markers ?? frame.Markers);
    private static LimitCutRecording Load(int run)
    {
        using var stream = new GZipStream(File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"lc-real-position-{run}.json.gz")), CompressionMode.Decompress);
        return JsonSerializer.Deserialize<LimitCutRecording>(stream)!;
    }
    private static void Check(bool value) { if (!value) throw new Exception("Real LC assertion failed"); }
}
