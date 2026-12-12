using System.Text.Json;
using SnappyCalls;
using SnappyCalls.Core;

internal static class AnoMechTests
{
    internal static void Run(Action<string, Action> test)
    {
        test("AnoMech: truth status echoes immediately without a cast", () =>
        {
            var observer = Started();
            var frame = Frame(.1, [Exdeath(1122)]);
            var lines = observer.Observe(frame);
            Check(lines.Any(l => l.Contains("Exdeath hint 1: REAL / LOOK AWAY")));
            Check(observer.State.AwaitingDebuff);
            Check(observer.Observe(frame with { TimeSeconds = .15 }).Count == 0);
        });
        test("AnoMech: Kefka hints echo before Exdeath and without opener", () =>
        {
            var observer = new AnoMechObserver(PlayerRole.Dps);
            var lines = observer.Observe(Frame(0, [Kefka()], markers: [new(0, 100, 678), new(0, 100, 675)]));
            Check(lines.SequenceEqual(["Kefka THUNDER visible hint: REAL", "Kefka BLIZZARD visible hint: FAKE"]));
            Check(!observer.State.Started);
        });
        test("AnoMech: duplicate marker events suppressed; later repetition announced", () =>
        {
            var observer = new AnoMechObserver(PlayerRole.Dps);
            Check(observer.Observe(Frame(0, [Kefka()], markers: [new(0, 100, 678)])).Count == 1);
            Check(observer.Observe(Frame(.1, [Kefka()], markers: [new(.1, 100, 678)])).Count == 0);
            Check(observer.Observe(Frame(1, [Kefka()], markers: [new(1, 100, 678)])).Count == 1);
        });
        test("AnoMech: wrong actor and unknown headmarker ignored", () =>
        {
            var observer = new AnoMechObserver(PlayerRole.Dps);
            Check(observer.Observe(Frame(0, [Kefka()], markers: [new(0, 999, 678), new(0, 100, 500)])).Count == 0);
        });
        test("AnoMech: Chaos real/fake shapes do not wait for complete sets", () =>
        {
            foreach (var real in new[] { false, true })
            foreach (var inferno in new[] { false, true })
            {
                var observer = new AnoMechObserver(PlayerRole.Dps);
                var actor = new ActorSnapshot(102, AnoMechP4Ids.Chaos, inferno ? AnoMechP4Ids.Inferno : AnoMechP4Ids.Tsunami, 0, 9,
                    [new(AnoMechP4Ids.TruthStatus, 0, 0, real ? (ushort)1120 : (ushort)1119)]);
                var lines = observer.Observe(Frame(0, [actor]));
                Check(lines.Contains(inferno ? (real ? "INFERNO TWISTER" : "INFERNO DONUT") : (real ? "TSUNAMI DONUT" : "TSUNAMI TWISTER")));
            }
        });
        test("AnoMech: first 51/76s and second 36/61s use correct sets", () =>
        {
            foreach (var firstShort in new[] { false, true })
            foreach (var secondShort in new[] { false, true })
            {
                var observer = Started();
                observer.Observe(Frame(.1, [Exdeath(1122)]));
                observer.Observe(Frame(.2, [Exdeath(1122)], [new(AnoMechP4Ids.Lightning, firstShort ? 51 : 76, 101)]));
                observer.Observe(Frame(.3, [Exdeath(null)]));
                observer.Observe(Frame(.4, [Exdeath(1121)]));
                var lines = observer.Observe(Frame(.5, [Exdeath(1121)], [new(AnoMechP4Ids.Acceleration, secondShort ? 36 : 61, 101)]));
                Check(observer.State.Complete && observer.State.Fault == null);
                Check(observer.State.SetLines(firstShort ? 0 : 1, PlayerRole.Support).Any(l => l.Text == "Spread on D"));
                Check(observer.State.SetLines(secondShort ? 0 : 1, PlayerRole.Support).Any(l => l.Text == "MOVE"));
                Check(lines.Any(l => l.Contains("MOVE")));
            }
        });
        test("AnoMech: countdown crossing 18s does not trigger again", () =>
        {
            var observer = Started(); observer.Observe(Frame(.1, [Exdeath(1122)]));
            observer.Observe(Frame(.2, [Exdeath(1122)], [new(AnoMechP4Ids.Lightning, 51, 101)]));
            for (var n = 1; n <= 400; n++)
            {
                var lines = observer.Observe(Frame(.2 + n * .1, [Exdeath(1122)], [new(AnoMechP4Ids.Lightning, 51 - n * .1f, 101)]));
                Check(lines.All(l => !l.StartsWith("Debuff")));
            }
            Check(observer.State.SelectionCount == 1 && observer.State.Fault == null);
        });
        test("AnoMech: unknown duration and simultaneous debuffs are unresolved", () =>
        {
            var observer = Started(); observer.Observe(Frame(.1, [Exdeath(1122)]));
            var lines = observer.Observe(Frame(.2, [Exdeath(1122)], [new(AnoMechP4Ids.Lightning, 18, 101)]));
            Check(observer.State.Fault != null && lines.Any(l => l.StartsWith("Debuff")));
            observer = Started(); observer.Observe(Frame(.1, [Exdeath(1122)]));
            observer.Observe(Frame(.2, [Exdeath(1122)], [new(AnoMechP4Ids.Lightning, 51, 101), new(AnoMechP4Ids.Acceleration, 76, 101)]));
            Check(observer.State.Fault != null && observer.State.SelectionCount == 0);
        });
        test("AnoMech: mid-exercise capture echoes but never guesses wave", () =>
        {
            var observer = new AnoMechObserver(PlayerRole.Dps);
            var lines = observer.Observe(Frame(0, [Exdeath(1121)], [new(AnoMechP4Ids.Drop, 36, 101)]));
            Check(lines.Any(l => l.Contains("unsynchronized")) && lines.Any(l => l.StartsWith("Debuff")));
            Check(!observer.State.Started && observer.State.SelectionCount == 0);
        });
        test("AnoMech: missed frames stop assignments, visible hints still echoed", () =>
        {
            var observer = Started(); observer.Observe(Frame(.1, [Exdeath(1122)]));
            var lines = observer.Observe(Frame(2, [Exdeath(1121)], [new(AnoMechP4Ids.Drop, 36, 101)]));
            Check(observer.State.Fault != null && observer.State.SelectionCount == 0);
            Check(lines.Any(l => l.Contains("FAKE")) && lines.Any(l => l.StartsWith("Debuff")));
        });
        test("AnoMech: complete source-timed exercise, immediate echoes and final XOR", () =>
        {
            var observer = new AnoMechObserver(PlayerRole.Support);
            var outputs = Fixture().SelectMany(observer.Observe).ToArray();
            Check(observer.State.Complete && observer.State.Fault == null);
            Check(outputs.Count(l => l.StartsWith("Exdeath hint 1:")) == 1 && outputs.Count(l => l.StartsWith("Exdeath hint 2:")) == 1);
            Check(outputs.Contains("[1st] Spread on D") && outputs.Contains("[2nd] MOVE"));
            Check(outputs.Contains("Final resolution: THUNDER FAKE") && outputs.Contains("Final resolution: BLIZZARD REAL"));
            Check(outputs.Count(l => l == "Kefka THUNDER visible hint: REAL") == 4);
        });
        test("AnoMech: captured values survive JSON and reproduce exact callouts", () =>
        {
            var frames = Fixture();
            var live = frames.SelectMany(new AnoMechObserver(PlayerRole.Dps).Observe).ToArray();
            var recording = new CombatRecording { Frames = frames };
            recording.Validate();
            var restored = JsonSerializer.Deserialize<CombatRecording>(JsonSerializer.Serialize(recording))!;
            restored.Validate();
            var replay = restored.Frames.SelectMany(new AnoMechObserver(PlayerRole.Dps).Observe).ToArray();
            Check(live.SequenceEqual(replay));
        });
        test("AnoMech: missing markers never produce a final answer", () =>
        {
            var observer = new AnoMechObserver(PlayerRole.Dps);
            var lines = Fixture().Select(f => f with { Lockons = [] }).SelectMany(observer.Observe).ToArray();
            Check(lines.All(l => !l.StartsWith("Final resolution")));
            Check(lines.Any(l => l.StartsWith("Missing truth/visual hint")));
        });
        test("AnoMech: fresh opener clears old selections and announcements", () =>
        {
            var observer = new AnoMechObserver(PlayerRole.Dps);
            foreach (var frame in Fixture()) observer.Observe(frame);
            observer.Observe(Frame(120.05, [Kefka(AnoMechP4Ids.Opener)]));
            Check(!observer.State.Started && observer.State.Fault == null && observer.State.SelectionCount == 0);
            var lines = observer.Observe(Frame(120.1, [Exdeath(1122)]));
            Check(lines.Contains("Exdeath hint 1: REAL / LOOK AWAY"));
        });
        test("Recording rejects empty, reversed and malformed snapshots", () =>
        {
            Throws(() => new CombatRecording().Validate());
            Throws(() => new CombatRecording { Frames = [Frame(1, []), Frame(0, [])] }.Validate());
            Throws(() => new CombatRecording { Frames = [Frame(0, []) with { LocalStatuses = null! }] }.Validate());
        });
    }

    private static AnoMechObserver Started()
    {
        var observer = new AnoMechObserver(PlayerRole.Support);
        observer.Observe(Frame(0, [Kefka(AnoMechP4Ids.Opener)]));
        return observer;
    }

    private static CombatSnapshot Frame(double time, ActorSnapshot[] actors, StatusObservation[]? statuses = null, LockonObservation[]? markers = null)
        => new(time, 1363, true, 1, actors, statuses ?? [], markers ?? []);
    private static ActorSnapshot Kefka(uint action = 0, float elapsed = 0) => new(100, AnoMechP4Ids.Kefka, action, elapsed, 5, []);
    private static ActorSnapshot Exdeath(ushort? truth) => new(101, AnoMechP4Ids.Exdeath, 0, 0, 0,
        truth.HasValue ? [new(AnoMechP4Ids.TruthStatus, 0, 0, truth.Value)] : []);

    // Source-derived synthetic timing, not an actual AnoMech capture. No private scenario state is supplied to the observer.
    private static CombatSnapshot[] Fixture()
    {
        var result = new List<CombatSnapshot>();
        (double Time, uint Marker)[] markers = [(10.93, 678), (10.93, 676), (25.85, 678), (25.85, 676), (40.99, 678), (40.99, 676), (74.37, 678), (92.33, 675), (103.54, 677), (103.54, 675)];
        for (var i = 0; i <= 2400; i++)
        {
            var time = i * .05;
            uint action = 0; double castStart = 0;
            foreach (var cast in new[] { (1.45, AnoMechP4Ids.Opener), (74.45, AnoMechP4Ids.ThunderCharge), (92.41, AnoMechP4Ids.BlizzardCharge), (103.63, AnoMechP4Ids.ManaRelease) })
                if (time >= cast.Item1 && time < cast.Item1 + 5) { action = cast.Item2; castStart = cast.Item1; }
            var actors = new List<ActorSnapshot> { Kefka(action, (float)(time - castStart)) };
            actors.Add(Exdeath(time >= 11.28 && time < 21.82 ? (ushort)1122 : time >= 26.21 && time < 36.81 ? (ushort)1121 : null));
            uint chaosAction = 0; ushort chaosTruth = 0;
            if (time >= 16.42 && time < 25.51) chaosTruth = 1120;
            if (time >= 16.51 && time < 25.51) chaosAction = AnoMechP4Ids.Inferno;
            if (time >= 31.35 && time < 40.43) chaosTruth = 1119;
            if (time >= 31.43 && time < 40.43) chaosAction = AnoMechP4Ids.Tsunami;
            actors.Add(new(102, AnoMechP4Ids.Chaos, chaosAction, (float)(chaosAction == AnoMechP4Ids.Inferno ? time - 16.51 : chaosAction == AnoMechP4Ids.Tsunami ? time - 31.43 : 0), 9,
                chaosTruth == 0 ? [] : [new(AnoMechP4Ids.TruthStatus, 0, 0, chaosTruth)]));
            var local = new List<StatusObservation>();
            if (time >= 20.36 && time < 71.36) local.Add(new(AnoMechP4Ids.Lightning, (float)(71.36 - time), 101));
            if (time >= 35.28 && time < 96.28) local.Add(new(AnoMechP4Ids.Acceleration, (float)(96.28 - time), 101));
            var events = markers.Where(m => m.Time > time - .05 + .000001 && m.Time <= time + .000001).Select(m => new LockonObservation(m.Time, 100, m.Marker)).ToArray();
            result.Add(Frame(time, actors.ToArray(), local.ToArray(), events));
        }
        return result.ToArray();
    }

    private static void Check(bool condition) { if (!condition) throw new InvalidOperationException("AnoMech assertion failed."); }
    private static void Throws(Action action)
    {
        try { action(); } catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Expected invalid recording to be rejected.");
    }
}
