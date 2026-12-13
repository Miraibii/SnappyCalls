using System.IO.Compression;
using System.Text.Json;
using SnappyCalls;
using SnappyCalls.Core;

internal static class AutomaticPracticeTests
{
    internal static void Run(Action<string, Action> test)
    {
        test("Automatic practice: unsupported announcements cannot revive stale bosses from the previous exercise", () =>
        {
            var lifecycle = new AutomaticPracticeLifecycle();
            lifecycle.Observe(Frame(0, Boss(0x4000FE10)), true);
            lifecycle.Start(AutomaticPractice.ParseStart("[AnoMech] Starting: Dancing Mad — P3 Black Hole"), 1);
            Check(lifecycle.UnsupportedScenario && lifecycle.Target == null);
            Check(lifecycle.Observe(Frame(1.05, Boss(0x4000FE10)), true) == null);
            lifecycle.Start(AutomaticPractice.ParseStart("[AnoMech] Starting: Dancing Mad — P4 Kefka Says"), 2);
            Check(!lifecycle.UnsupportedScenario && lifecycle.Observe(Frame(2.05, Boss(0x4000FE10)), true)?.Key == "umad");
        });
        test("Automatic practice: disabling recognition clears unsupported-scene ownership before anonymous detection resumes", () =>
        {
            var lifecycle = new AutomaticPracticeLifecycle(); lifecycle.Start(null, 0);
            Check(lifecycle.UnsupportedScenario);
            Check(lifecycle.Observe(Frame(1, Boss(0x4000FE10)), false) == null && !lifecycle.UnsupportedScenario);
            Check(lifecycle.Observe(Frame(2, Boss(0x4000FE10)), true)?.Key == "umad");
        });
        test("Automatic practice: source-format announcements map every known zone and both UMAD modes", () =>
        {
            foreach (var e in UltimateCatalog.Encounters.Where(e => e.Kind == UltimateModuleKind.CastPack))
            {
                var name = e.Name[..e.Name.LastIndexOf(" (", StringComparison.Ordinal)];
                Check(AutomaticPractice.ParseStart($"[AnoMech] Starting: {name} — P1 Practice (Solo)")?.EncounterId == e.Id);
            }
            Check(AutomaticPractice.ParseStart("[AnoMech] Starting: Dancing Mad — P4 Kefka Says")?.Key == "umad");
            Check(AutomaticPractice.ParseStart("[AnoMech] Starting: Dancing Mad — P3 Limit Cut (Solo)")?.Key == "umad/p3-lc");
            Check(AutomaticPractice.ParseStart("[AnoMech] Starting: Dancing Mad — P3 Black Hole") == null);
            Check(AutomaticPractice.ParseStart("Party: [AnoMech] Starting: Dancing Mad — P4 Kefka Says") == null);
            Check(AutomaticPractice.ParseStart("[AnoMech] Starting: Unknown — P4 Kefka Says") == null);
        });
        test("Automatic practice: loaded plugin alone and real server actors do not establish practice", () =>
        {
            var lifecycle = new AutomaticPracticeLifecycle();
            Check(lifecycle.Observe(Frame(0), true) == null);
            Check(lifecycle.Observe(Frame(.1, Boss(0x40004142)), true) == null);
            Check(lifecycle.Observe(Frame(.2, Boss(0x4000FE10)), false) == null);
            Check(AutomaticPractice.IsSimulated(0xE0000001) && !AutomaticPractice.IsSimulated(0xE0000000));
        });
        test("Automatic practice: P4 detection works in an inn with client combat false", () =>
        {
            var lifecycle = new AutomaticPracticeLifecycle();
            Check(lifecycle.Observe(Frame(5, Boss(0x4000FE10)), true)?.Key == "umad");
            var generation = lifecycle.Generation;
            Check(lifecycle.Observe(Frame(5.1, Boss(0x4000FE10)), true)?.Key == "umad");
            Check(lifecycle.Generation == generation);
        });
        test("Automatic practice: each enabled basic pack recognizes simulated actor and action evidence", () =>
        {
            foreach (var e in UltimateCatalog.Encounters.Where(e => e.Kind == UltimateModuleKind.CastPack))
            {
                var c = e.Calls.First();
                var frame = Frame(1, new ActorSnapshot(0x4000FE10, c.ActorBaseIds[0], c.ActionIds[0], 0, 5, []));
                var target = AutomaticPractice.Detect(frame);
                Check(target?.EncounterId == e.Id);
                var calls = new UltimateCastObserver(e).Observe(frame with { Territory = target!.Territory, InCombat = true });
                Check(calls.Count == 1 && calls[0].CallId == c.Id);
            }
        });
        test("Automatic practice: repeat start resets the same exercise without combat or territory transitions", () =>
        {
            var lifecycle = new AutomaticPracticeLifecycle();
            lifecycle.Start(new("umad", 1363), 0);
            var generation = lifecycle.Generation;
            lifecycle.Start(new("umad", 1363), 5);
            Check(lifecycle.Generation == generation + 1);
            Check(lifecycle.Observe(Frame(5.1, Boss(0x4000FE10)), true)?.Key == "umad");
        });
        test("Automatic practice: missing context expires ownership and disabled/manual/replay mode cancels it", () =>
        {
            var lifecycle = new AutomaticPracticeLifecycle();
            lifecycle.Observe(Frame(0, Boss(0x4000FE10)), true);
            Check(lifecycle.Observe(Frame(.5), true) != null);
            Check(lifecycle.Observe(Frame(1.1), true) == null);
            lifecycle.Start(new("umad", 1363), 2);
            Check(lifecycle.Observe(Frame(2.1, Boss(0x4000FE10)), false) == null);
            lifecycle.Start(new("umad", 1363), 3);
            Check(lifecycle.Observe(Frame(18.1), true) == null);
        });
        test("Automatic practice: LC requires its exact boss aura and resets when that aura disappears", () =>
        {
            var lifecycle = new AutomaticPracticeLifecycle();
            var boss = new ActorSnapshot(0x4000FE20, UmadLimitCutIds.Boss, 0, 0, 0,
                [new(UmadLimitCutIds.ContextStatus, 60, 0, UmadLimitCutIds.ContextParam)]);
            Check(lifecycle.Observe(Frame(0, boss), true)?.LimitCut == true);
            var generation = lifecycle.Generation;
            Check(lifecycle.Observe(Frame(.05), true) == null);
            Check(lifecycle.Observe(Frame(.1, boss), true)?.LimitCut == true);
            Check(lifecycle.Generation > generation);
            Check(AutomaticPractice.Detect(Frame(1, boss with { Statuses = [] }))?.LimitCut != true);
        });
        test("Automatic practice: changing the scenario immediately discards the previous observer generation", () =>
        {
            var lifecycle = new AutomaticPracticeLifecycle();
            lifecycle.Observe(Frame(0, Boss(0x4000FE10)), true);
            var before = lifecycle.Generation;
            lifecycle.Start(AutomaticPractice.ParseStart("[AnoMech] Starting: The Epic of Alexander — P1 Fluid Swing"), .1);
            Check(lifecycle.Target?.EncounterId == "tea" && lifecycle.Generation > before);
            lifecycle.Start(null, .2);
            Check(lifecycle.Target == null);
        });
        test("Automatic practice: recorded P4 runs retain exactly six early calls across two automatic restarts", () =>
        {
            foreach (var name in new[] { "anomech-p4-latest-complete.json.gz", "umad-real-p4-1.json.gz" })
            {
                using var input = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));
                using var gzip = new GZipStream(input, CompressionMode.Decompress);
                var capture = JsonSerializer.Deserialize<CombatRecording>(gzip)!;
                var lifecycle = new AutomaticPracticeLifecycle();
                List<RaidCallout>? first = null;
                for (var pull = 0; pull < 2; pull++)
                {
                    lifecycle.Start(new("umad", 1363), capture.Frames[0].TimeSeconds);
                    var solver = new RaidCalloutSolver(); var calls = new List<RaidCallout>();
                    var outbox = new RaidChatOutbox(); var sent = new List<(double At, QueuedRaidMessage Message)>();
                    foreach (var frame in capture.Frames)
                    {
                        if (lifecycle.Observe(frame, true)?.Key != "umad") continue;
                        var next = solver.Observe(frame); calls.AddRange(next); outbox.Enqueue(next, true);
                        if (outbox.Take(frame.TimeSeconds) is { } message) sent.Add((frame.TimeSeconds, message));
                    }
                    for (var now = capture.Frames[^1].TimeSeconds; now < capture.Frames[^1].TimeSeconds + 8; now += .05)
                        if (outbox.Take(now) is { } message) sent.Add((now, message));
                    var instructions = sent.Where(x => x.Message.Key.Length > 0).ToArray();
                    Check(instructions.Length == 6 && instructions.Select(x => x.Message.Key).Distinct().Count() == 6);
                    for (var i = 1; i < sent.Count; i++) Check(sent[i].At - sent[i - 1].At >= 1.099);
                    Check(calls.Count == 6 && calls.Select(c => c.Key).Distinct().Count() == 6);
                    if (first != null) Check(calls.SequenceEqual(first));
                    first = calls;
                    var release = capture.Frames.First(f => f.Actors.Any(a => a.ActionId == AnoMechP4Ids.ManaRelease));
                    Check(calls.Count(c => c.Key is "thunder" or "ice") == 2 &&
                        calls.Where(c => c.Key is "thunder" or "ice").All(c => c.ObservedAtSeconds < release.TimeSeconds + .2));
                    var finish = release.TimeSeconds + release.Actors.First(a => a.ActionId == AnoMechP4Ids.ManaRelease).TotalSeconds;
                    Check(instructions.Where(x => x.Message.Key is "thunder" or "ice").All(x => finish - x.At > 3));
                }
            }
        });
    }

    private static ActorSnapshot Boss(uint entity) => new(entity, AnoMechP4Ids.Kefka, 0, 0, 0, []);
    private static CombatSnapshot Frame(double time, params ActorSnapshot[] actors) => new(time, 177, false, 1, actors, [], []);
    private static void Check(bool value) { if (!value) throw new InvalidOperationException("Automatic practice assertion failed"); }
}
