using System.IO.Compression;
using System.Text.Json;
using SnappyCalls;
using SnappyCalls.Core;

internal static class RaidCalloutTests
{
    internal static void Run(Action<string, Action> test)
    {
        test("Raid: latest complete user run reproduces all six recorded instructions", () =>
        {
            var calls = Replay(Load("anomech-p4-latest-complete.json.gz"));
            Equal(calls.Select(c => c.Text), ["[1st] Gaze - Look Away", "Tsunami - Donut (STAY)", "[2nd] Gaze - Look Away", "Inferno - AOE (MOVE)", "Thunder - FAKE", "Ice - REAL"]);
            Check(calls.Count == 6 && calls.All(c => !c.Text.Contains("SnappyCalls")));
        });
        test("Raid: latest final truth matches later real ice and fake thunder helper casts", () =>
        {
            var frames = Load("anomech-p4-latest-complete.json.gz");
            var later = frames.Where(f => f.TimeSeconds > 112.8 && f.TimeSeconds < 118).SelectMany(f => f.Actors).Where(a => a.BaseId == 9020).Select(a => a.ActionId).ToHashSet();
            Check(later.Contains(0xBA98) && later.Contains(0xBAA1));
            Check(!later.Contains(0xBA9E) && !later.Contains(0xBA9F));
            var calls = Replay(frames); Check(calls.Single(c => c.Key == "thunder").Text == "Thunder - FAKE");
            Check(calls.Single(c => c.Key == "ice").Text == "Ice - REAL");
            Check(frames.Where(f => f.TimeSeconds > 89 && f.TimeSeconds < 95).SelectMany(f => f.Actors).Any(a => a.ActionId == 0xBB22));
            Check(frames.Where(f => f.TimeSeconds > 112 && f.TimeSeconds < 118).SelectMany(f => f.Actors).Any(a => a.ActionId == 0xBB24));
        });
        test("Party: latest replay sends six exact texts before final release with pacing", () =>
        {
            var frames = Load("anomech-p4-latest-complete.json.gz"); var solver = new RaidCalloutSolver(); var outbox = new RaidChatOutbox();
            var delivered = new List<(double At, string Text)>();
            foreach(var frame in frames)
            {
                outbox.Enqueue(solver.Observe(frame), true);
                if (outbox.Take(frame.TimeSeconds) is { } message) delivered.Add((frame.TimeSeconds, message.Text));
            }
            Check(delivered.Count(c => c.Text != "--------------") == 6);
            var release = frames.First(f => f.Actors.Any(a => a.ActionId == AnoMechP4Ids.ManaRelease));
            var actor = release.Actors.First(a => a.ActionId == AnoMechP4Ids.ManaRelease);
            var end = release.TimeSeconds + actor.TotalSeconds - actor.ElapsedSeconds;
            Check(end - delivered.Single(c => c.Text == "Ice - REAL").At > 5.5);
            Check(delivered.All(c => !c.Text.Contains("SnappyCalls")));
            for(int i=1;i<delivered.Count;i++) Check(delivered[i].At-delivered[i-1].At >= 1.1);
        });
        test("Practice Party: only explicit active live practice with an actual party can send", () =>
        {
            Check(!RaidOutputPolicy.HasPracticeServerParty(0));
            Check(!RaidOutputPolicy.HasPracticeServerParty(0xFFFFFFFF));
            Check(RaidOutputPolicy.HasPracticeServerParty(123456789012));
            Check(RaidOutputPolicy.CanSendPracticeParty(true, true, 2, true, false));
            Check(!RaidOutputPolicy.CanSendPracticeParty(false, true, 8, true, false));
            Check(!RaidOutputPolicy.CanSendPracticeParty(true, false, 8, true, false));
            Check(!RaidOutputPolicy.CanSendPracticeParty(true, true, 1, true, false));
            Check(!RaidOutputPolicy.CanSendPracticeParty(true, true, 8, false, false));
            Check(!RaidOutputPolicy.CanSendPracticeParty(true, true, 8, true, true));
        });
        test("Raid: ending a recording during first gaze cannot synthesize missing calls", () =>
        {
            var result = Replay(Load("anomech-p4-latest-complete.json.gz").Where(f => f.TimeSeconds < 18).ToArray());
            Check(result.Count == 1 && result[0].Key == "gaze:0");
        });
        test("Raid: runtime capture yields exactly six group calls in reveal order", () =>
        {
            var calls = Replay(Load());
            Equal(calls.Select(c => c.Text), ["[1st] Gaze - Look", "Tsunami - Donut (STAY)", "[2nd] Gaze - Look Away", "Inferno - AOE (MOVE)", "Thunder - FAKE", "Ice - FAKE"]);
            Check(calls.Select(c => c.Key).Distinct().Count() == 6);
        });
        test("Raid: group output does not depend on personal debuffs", () =>
        {
            var frames = Load().Select(f => f with { LocalStatuses = [] }).ToArray();
            Check(Replay(frames).Count == 6);
            Check(Replay(frames).All(c => !c.Text.Contains("Stack") && !c.Text.Contains("Lightning") && !c.Text.Contains("Charge")));
        });
        test("Raid: all gaze and Chaos truth combinations retain the six-call budget", () =>
        {
            foreach (var first in new[] { false, true })
            foreach (var second in new[] { false, true })
            foreach (var inferno in new[] { false, true })
            foreach (var tsunami in new[] { false, true })
            {
                var frames = Load().Select(f => f with { Actors = f.Actors.Select(a => a with
                {
                    Statuses = a.Statuses.Select(s => s.StatusId != AnoMechP4Ids.TruthStatus ? s : s with
                    {
                        Param = a.BaseId == AnoMechP4Ids.Exdeath
                            ? (ushort)((f.TimeSeconds < 25 ? first : second) ? 1122 : 1121)
                            : (ushort)((f.TimeSeconds < 30 ? tsunami : inferno) ? 1120 : 1119),
                    }).ToArray(),
                }).ToArray() }).ToArray();
                var calls = Replay(frames); Check(calls.Count == 6);
                Check(calls.Single(c => c.Key == "gaze:0").Text == (first ? "[1st] Gaze - Look Away" : "[1st] Gaze - Look"));
                Check(calls.Single(c => c.Key == "gaze:1").Text == (second ? "[2nd] Gaze - Look Away" : "[2nd] Gaze - Look"));
                Check(calls.Single(c => c.Key == "inferno").Text == (inferno ? "Inferno - AOE (MOVE)" : "Inferno - Donut (STAY)"));
                Check(calls.Single(c => c.Key == "tsunami").Text == (tsunami ? "Tsunami - Donut (STAY)" : "Tsunami - AOE (MOVE)"));
            }
        });
        test("Raid: ambiguous duplicate boss actors suppress group calls", () =>
        {
            var frames = Load().Select(f => f with { Actors = f.Actors.Concat(f.Actors.Where(a => a.BaseId == AnoMechP4Ids.Exdeath)
                .Select(a => a with { EntityId = 999 })).ToArray() }).ToArray();
            Check(Replay(frames).Count == 0);
        });
        test("Raid: duplicated frames never exceed six calls", () =>
        {
            var frames = Load().SelectMany(f => new[] { f, f }).ToArray();
            Check(Replay(frames).Count == 6);
        });
        test("Raid: missing visual data omits finals rather than assuming real", () =>
        {
            var frames = Load().Select(f => f with { Lockons = [] }).ToArray();
            var result = Replay(frames); Check(result.Count == 4 && result.All(c => c.Key is not ("ice" or "thunder")));
        });
        test("Raid: missing one charge omits only that element's final", () =>
        {
            var frames = Load().Select(f => f with { Lockons = f.Lockons.Where(m => !(f.TimeSeconds > 78 && f.TimeSeconds < 79 && m.MarkerId == 677)).ToArray() }).ToArray();
            var result = Replay(frames);
            Check(result.Count == 5 && result.Any(c => c.Key == "ice") && result.All(c => c.Key != "thunder"));
        });
        test("Raid: final visual is called before cast start with enough recorded lead", () =>
        {
            var frames = Load(); var result = Replay(frames);
            var cast = frames.First(f => f.Actors.Any(a => a.ActionId == AnoMechP4Ids.ManaRelease));
            var actor = cast.Actors.First(a => a.ActionId == AnoMechP4Ids.ManaRelease);
            foreach (var call in result.Where(c => c.Key is "thunder" or "ice"))
            {
                Check(call.ObservedAtSeconds < cast.TimeSeconds);
                Check(cast.TimeSeconds + actor.TotalSeconds - actor.ElapsedSeconds - call.ObservedAtSeconds > 6.7);
            }
        });
        test("Raid: final results agree with the recorded later fake attack variants", () =>
        {
            var frames = Load(); var calls = Replay(frames);
            var later = frames.Where(f => f.TimeSeconds > 115).SelectMany(f => f.Actors).Where(a => a.BaseId == 9020).Select(a => a.ActionId).ToHashSet();
            // Independent source facts: UmadConstants BA9F/BAA1 = Thunder real/fake animation,
            // BA98/BA9E = Blizzard real/fake animation. These are the later observed helper casts.
            Check(later.Contains(0xBAA1) && !later.Contains(0xBA9F));
            Check(later.Contains(0xBA9E) && !later.Contains(0xBA98));
            Check(calls.Single(c => c.Key == "thunder").Text == "Thunder - FAKE");
            Check(calls.Single(c => c.Key == "ice").Text == "Ice - FAKE");
            Check(calls.Where(c => c.Key is "thunder" or "ice").All(c => c.ObservedAtSeconds < 108));
        });
        test("Raid: unknown truth is not converted into a real call", () =>
        {
            var frames = Load().Select(f => f with { Actors = f.Actors.Select(a => a.BaseId == AnoMechP4Ids.Exdeath && f.TimeSeconds < 25
                ? a with { Statuses = a.Statuses.Select(s => s.StatusId == AnoMechP4Ids.TruthStatus ? s with { Param = 999 } : s).ToArray() } : a).ToArray() }).ToArray();
            var result = Replay(frames);
            Check(result.All(c => c.Key != "gaze:0") && result.Any(c => c.Key == "gaze:1"));
        });
        test("Raid: late first Grand Cross never shifts second gaze into first", () =>
        {
            var frames = Load().Select(f => f with { Actors = f.Actors.Select(a => a.ActionId == AnoMechP4Ids.GrandCross && f.TimeSeconds < 25
                ? a with { ElapsedSeconds = 2 } : a).ToArray() }).ToArray();
            var result = Replay(frames);
            Check(result.Count == 0);
        });
        test("Raid: mid-P4 activation produces no unsynchronized calls", () =>
        {
            Check(Replay(Load().Where(f => f.TimeSeconds > 14).ToArray()).Count == 0);
        });
        test("Raid: fresh opener resets call budget for a new exercise", () =>
        {
            var first = Load(); var last = first[^1].TimeSeconds + 1;
            var second = first.Select(f => f with { TimeSeconds = f.TimeSeconds + last,
                Lockons = f.Lockons.Select(m => m with { TimeSeconds = m.TimeSeconds + last }).ToArray() });
            Check(Replay(first.Concat(second).ToArray()).Count == 12);
        });
        test("Raid: duplicate snapshots emit each key once per opener and allow the same six keys next pull", () =>
        {
            var solver = new RaidCalloutSolver();
            var frames = Load();
            var first = frames.SelectMany(frame => solver.Observe(frame).Concat(solver.Observe(frame))).ToArray();
            var shift = frames[^1].TimeSeconds + 1;
            var second = frames.Select(frame => frame with
            {
                TimeSeconds = frame.TimeSeconds + shift,
                Lockons = frame.Lockons.Select(m => m with { TimeSeconds = m.TimeSeconds + shift }).ToArray(),
            }).SelectMany(frame => solver.Observe(frame).Concat(solver.Observe(frame))).ToArray();
            Check(first.Length == 6 && first.Select(c => c.Key).Distinct().Count() == 6);
            Check(second.Length == 6 && second.Select(c => c.Key).Distinct().Count() == 6);
            Equal(first.Select(c => c.Key), second.Select(c => c.Key));
            Equal(first.Select(c => c.Text), second.Select(c => c.Text));
            Check(second.All(c => c.ObservedAtSeconds > frames[^1].TimeSeconds));
        });
        test("Raid: observation gaps suppress later calls", () =>
        {
            var result = Replay(Load().Where(f => f.TimeSeconds < 18 || f.TimeSeconds > 20).ToArray());
            Check(result.Count == 1 && result[0].Key == "gaze:0");
        });
        test("Server markers: positive and negative offsets normalize to canonical IDs", () =>
        {
            foreach (var offset in new[] { 100, -100 })
            {
                var calibration = new HeadmarkerCalibration();
                calibration.Normalize([new(0, 1, (uint)(218 + offset))], true, new HashSet<uint> { 1 });
                Check(calibration.Ready && calibration.Offset == offset);
                var canonical = new uint[] { 675, 676, 677, 678 };
                var normalized = calibration.Normalize(canonical.Select(id => new LockonObservation(1, 100, (uint)(id + offset))).ToArray(), false, new HashSet<uint> { 1 });
                Check(normalized.Select(m => m.MarkerId).SequenceEqual(canonical));
            }
        });
        test("Server markers: current P1 tankbuster 218 preserves all canonical Kefka IDs without a false offset", () =>
        {
            // Independent pinned cactbot/BossMod fact: P1 tankbuster is 0x00DA, not the old 0x00ED.
            // A stale 237 baseline on actual 218 would invent offset -19 and misread 675 as 694.
            Check(UmadDutyIds.FirstPullHeadmarker == 218);
            var calibration = new HeadmarkerCalibration();
            var players = new HashSet<uint> { 1 };
            var first = calibration.Normalize([new(0, 1, 218)], true, players);
            Check(calibration.Ready && calibration.Offset == 0 && first.Single().MarkerId == 218);
            var canonical = new uint[] { 675, 676, 677, 678 };
            var actual = calibration.Normalize(canonical.Select(id => new LockonObservation(1, 100, id)).ToArray(), false, players);
            Check(actual.Select(m => m.MarkerId).SequenceEqual(canonical));
        });
        test("Server markers: fresh pull components discard old offset and queued output even when the clock restarts", () =>
        {
            var players = new HashSet<uint> { 1 };
            var calibration = new HeadmarkerCalibration();
            var outbox = new RaidChatOutbox();
            calibration.Normalize([new(0, 1, 218 + 45)], true, players);
            Check(calibration.Offset == 45);
            Check(calibration.Normalize([new(100, 100, 675 + 45)], false, players).Single().MarkerId == 675);
            outbox.Enqueue([new("thunder", "Thunder - REAL", 100), new("ice", "Ice - FAKE", 100)], false);
            Check(outbox.Take(100)?.Key == "thunder" && outbox.Count == 1);

            // Mirrors the components replaced/cleared by the runtime's fresh-pull branch.
            // This does not claim to execute Dalamud duty/condition events.
            calibration = new HeadmarkerCalibration(); outbox.Clear();
            Check(!calibration.Ready && calibration.Offset == null && outbox.Count == 0);
            calibration.Normalize([new(0, 1, 218 - 70)], true, players);
            Check(calibration.Offset == -70);
            Check(calibration.Normalize([new(1, 100, 678 - 70)], false, players).Single().MarkerId == 678);
            outbox.Enqueue([new("gaze:0", "[1st] Gaze - Look", 1)], false);
            Check(outbox.Take(1)?.Key == "gaze:0" && outbox.Count == 0);
        });
        test("Server markers: late or non-player baseline is rejected for the whole pull", () =>
        {
            var calibration = new HeadmarkerCalibration();
            Check(calibration.Normalize([new(0, 100, 678)], false, new HashSet<uint> { 1 }).Length == 0);
            Check(!calibration.Ready && calibration.Issue != null);
            calibration.Normalize([new(1, 1, 218)], true, new HashSet<uint> { 1 }); Check(!calibration.Ready);
        });
        test("Server-shaped replay: shifted runtime markers reproduce all six calls", () =>
        {
            var calibration = new HeadmarkerCalibration();
            calibration.Normalize([new(0, 1, 218 + 123)], true, new HashSet<uint> { 1 });
            var frames = Load().Select(f => f with { Lockons = calibration.Normalize(
                f.Lockons.Select(m => m with { MarkerId = m.MarkerId + 123 }).ToArray(), false, new HashSet<uint> { 1 }) }).ToArray();
            Equal(Replay(frames).Select(c => c.Text), Replay(Load()).Select(c => c.Text));
        });
        test("Party: route requires explicit choice, native bridge, party and calibration", () =>
        {
            Check(RaidOutputPolicy.CanSendParty(true, true, 8, true, false));
            Check(!RaidOutputPolicy.CanSendParty(false, true, 8, true, false));
            Check(!RaidOutputPolicy.CanSendParty(true, false, 8, true, false));
            Check(!RaidOutputPolicy.CanSendParty(true, true, 1, true, false));
            Check(!RaidOutputPolicy.CanSendParty(true, true, 8, false, false));
            Check(!RaidOutputPolicy.CanSendParty(true, true, 8, true, true));
        });
        test("Party: exact player message, bounded pacing, separator and stale expiry", () =>
        {
            var outbox = new RaidChatOutbox();
            outbox.Enqueue([new("thunder", "Thunder - REAL", 0), new("ice", "Ice - FAKE", 0)], true);
            Check(outbox.Take(0)?.Text == "Thunder - REAL"); Check(outbox.Take(.5) == null);
            var ice = outbox.Take(1.11); Check(ice?.Text == "Ice - FAKE" && ice.ObservedAtSeconds == 0);
            Check(outbox.Take(2.22)?.Text == "--------------");
            outbox.Enqueue([new("ice", "Ice - REAL", 3)], false); Check(outbox.Take(7) == null && outbox.Count == 0);
            outbox.Enqueue([new("ice", "Ice - REAL", 8)], false); outbox.Clear(); Check(outbox.Take(8) == null);
        });
    }

    private static CombatSnapshot[] Load(string name = "anomech-p4-runtime.json.gz")
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));
        using var stream = new GZipStream(file, CompressionMode.Decompress);
        return JsonSerializer.Deserialize<CombatRecording>(stream)!.Frames;
    }
    private static List<RaidCallout> Replay(CombatSnapshot[] frames)
    {
        var solver = new RaidCalloutSolver(); return frames.SelectMany(solver.Observe).ToList();
    }
    private static void Equal(IEnumerable<string> a, IEnumerable<string> b)
    {
        if (!a.SequenceEqual(b)) throw new InvalidOperationException("Unexpected raid callouts: " + string.Join("; ", a));
    }
    private static void Check(bool condition) { if (!condition) throw new InvalidOperationException("Raid callout assertion failed."); }
}
