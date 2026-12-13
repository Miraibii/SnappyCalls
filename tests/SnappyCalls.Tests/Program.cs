using System.Text.Json;
using SnappyCalls;
using SnappyCalls.Core;
using SnappyCalls.Live;

var passed = 0;
Run("Unconfigured profile blocks live detection", () => Assert(new EncounterIds().Validate().Count > 10));
Run("Complete synthetic profile and JSON roundtrip", () =>
{
    var copy = JsonSerializer.Deserialize<EncounterIds>(JsonSerializer.Serialize(Profile(), EncounterIds.JsonOptions), EncounterIds.JsonOptions)!;
    Assert(copy.Validate().Count == 0);
});
Run("Ambiguous action/status IDs and nonfinite timers rejected", () =>
{
    var ids = Profile();
    ids.Actions[Trigger.ExDeathFake] = ids.Actions[Trigger.ExDeathReal];
    ids.DropStatusIds = ids.LightningStatusIds;
    ids.ShortLongThresholdSeconds = float.NaN;
    Assert(ids.Validate().Count == 3);
});
Run("Null profile arrays fail validation without crashing", () =>
{
    var ids = Profile();
    ids.Territories = null!;
    ids.LightningStatusIds = null!;
    ids.Actions[Trigger.ExDeathReal] = null!;
    Assert(ids.Validate().Count >= 3);
});
Run("Role positions and exact chronology", () =>
{
    var state = new EncounterState();
    foreach (var t in new[] { Trigger.ExDeathReal, Trigger.LightningShort, Trigger.ExDeathFake, Trigger.AccelerationLong, Trigger.InfernoReal, Trigger.TsunamiFake }) Assert(state.Apply(t));
    Equal(state.SetLines(0, PlayerRole.Support).Select(l => l.Text), ["Spread on D", "Gaze REAL / LOOK AWAY", "INFERNO TWISTER"]);
    Equal(state.SetLines(1, PlayerRole.Dps).Select(l => l.Text), ["Stack on C", "MOVE", "Gaze FAKE / LOOK", "TSUNAMI TWISTER"]);
});
Run("All body/role/timer/real combinations", () =>
{
    foreach (var role in Enum.GetValues<PlayerRole>())
    foreach (var kind in new[] { DebuffKind.Lightning, DebuffKind.Drop })
    foreach (var shortTimer in new[] { false, true })
    foreach (var real in new[] { false, true })
    {
        var state = new EncounterState();
        state.Apply(real ? Trigger.ExDeathReal : Trigger.ExDeathFake);
        state.Apply(Mechanics.DebuffTrigger(kind, shortTimer));
        var spread = kind == DebuffKind.Lightning ? real : !real;
        var letter = role == PlayerRole.Support ? (spread ? "D" : "A") : (spread ? "B" : "C");
        Assert(state.SetLines(shortTimer ? 0 : 1, role).Any(l => l.Text == $"{(spread ? "Spread" : "Stack")} on {letter}"));
        Assert(state.SetLines(shortTimer ? 1 : 0, role).All(l => !l.Key.EndsWith(":body")));
    }
});
Run("Acceleration first, body second, both in same set", () =>
{
    var state = new EncounterState();
    foreach (var t in new[] { Trigger.ExDeathFake, Trigger.AccelerationShort, Trigger.ExDeathReal, Trigger.DropShort }) state.Apply(t);
    Equal(state.SetLines(0, PlayerRole.Support).Select(l => l.Text), ["Stack on A", "MOVE", "Gaze FAKE / LOOK"]);
    Assert(state.SetLines(1, PlayerRole.Support)[0].Text == "Stack on A");
});
Run("Chaos truth table", () =>
{
    foreach (var real in new[] { false, true })
    {
        var state = new EncounterState(); state.Apply(Trigger.ExDeathReal);
        state.Apply(real ? Trigger.InfernoReal : Trigger.InfernoFake);
        state.Apply(real ? Trigger.TsunamiReal : Trigger.TsunamiFake);
        Assert(state.SetLines(0, PlayerRole.Dps).Last().Text == (real ? "INFERNO TWISTER" : "INFERNO DONUT"));
        Assert(state.SetLines(1, PlayerRole.Dps).Last().Text == (real ? "TSUNAMI DONUT" : "TSUNAMI TWISTER"));
    }
});
Run("Automatic Last Fake XOR: both mechanics, all combinations and cue order", () =>
{
    foreach (var basis in new[] { false, true })
    foreach (var lastFake in new[] { false, true })
    foreach (var cueFirst in new[] { false, true })
    {
        var state = new EncounterState(); state.Apply(Trigger.ExDeathReal);
        var baseInputs = new[] { basis ? Trigger.ThunderReal : Trigger.ThunderFake, basis ? Trigger.BlizzardReal : Trigger.BlizzardFake };
        var cues = new[] { lastFake ? Trigger.LastThunderFake : Trigger.LastThunderReal, lastFake ? Trigger.LastBlizzardFake : Trigger.LastBlizzardReal };
        foreach (var t in cueFirst ? cues : baseInputs) state.Apply(t);
        Assert(state.KefkaLines(false).Count == 0);
        foreach (var t in cueFirst ? baseInputs : cues) state.Apply(t);
        Assert(state.KefkaLines(false).Count == 2);
        Assert(state.KefkaLines(false).All(l => l.Text.EndsWith((basis ^ lastFake) ? "REAL" : "FAKE")));
    }
});
Run("Missing first debuff stops the machine", () =>
{
    var state = new EncounterState(); state.Apply(Trigger.ExDeathReal);
    Assert(!state.Apply(Trigger.ExDeathFake)); Assert(state.Fault != null);
    Assert(!state.Apply(Trigger.DropShort));
});
Run("Duplicate body picks and contradictory cues fail closed", () =>
{
    var state = new EncounterState();
    foreach (var t in new[] { Trigger.ExDeathReal, Trigger.DropShort, Trigger.ExDeathFake }) state.Apply(t);
    Assert(!state.Apply(Trigger.LightningLong)); Assert(state.Fault != null);
    state.Reset(); state.Apply(Trigger.ExDeathReal); state.Apply(Trigger.ThunderReal);
    Assert(!state.Apply(Trigger.ThunderReal)); Assert(state.Fault == null);
    state.Apply(Trigger.ThunderFake); Assert(state.Fault != null);
    var faultRevision = state.Revision;
    state.Fail("Repeated observation must not generate a log every frame");
    Assert(state.Revision == faultRevision);
});
Run("Reset clears selections, faults and Kefka memory", () =>
{
    var state = new EncounterState(); state.Apply(Trigger.ExDeathReal); state.Apply(Trigger.DropShort); state.Apply(Trigger.ThunderReal); state.Apply(Trigger.LastThunderReal); state.Fail("test");
    state.Reset(); Assert(!state.Started && !state.Complete && state.Fault == null);
    Assert(state.SetLines(0, PlayerRole.Dps).Count == 0 && state.KefkaLines(false).Count == 0);
});
Run("Snapshot polling deduplicates cast and long-to-short timer crossing", () =>
{
    var ids = Profile(); var state = new EncounterState(); var tracker = new ObservationTracker(ids, state);
    tracker.Observe([], [], 0);
    Assert(tracker.Observe([Cast(ids, Trigger.ExDeathReal)], [], 0.1).SequenceEqual([Trigger.ExDeathReal]));
    Assert(tracker.Observe([Cast(ids, Trigger.ExDeathReal, 0.2f)], [new(201, 25, 100)], 0.2).SequenceEqual([Trigger.LightningLong]));
    for (var n = 1; n <= 200; n++) tracker.Observe([Cast(ids, Trigger.ExDeathReal, n / 10f)], [new(201, 25 - n / 10f, 100)], 0.2 + n / 10.0);
    Assert(state.ExdeathCount == 1 && state.SelectionCount == 1 && state.Fault == null);
    Assert(state.SetLines(1, PlayerRole.Dps)[0].Text == "Spread on B");
});
Run("Exactly 18 seconds is long; 17.99 is short", () =>
{
    foreach (var duration in new[] { 17.99f, 18f })
    {
        var ids = Profile(); var state = new EncounterState(); var tracker = new ObservationTracker(ids, state);
        tracker.Observe([], [], 0); tracker.Observe([Cast(ids, Trigger.ExDeathReal)], [], 0.1);
        Assert(tracker.Observe([], [new(201, duration, 100)], 0.2).Single() == (duration < 18 ? Trigger.LightningShort : Trigger.LightningLong));
    }
});
Run("Two identical Exdeath actions separated by a cast gap are distinct", () =>
{
    var ids = Profile(); var state = new EncounterState(); var tracker = new ObservationTracker(ids, state);
    tracker.Observe([], [], 0); tracker.Observe([Cast(ids, Trigger.ExDeathReal)], [], 0.1);
    tracker.Observe([], [new(201, 10, 100)], 0.2);
    tracker.Observe([Cast(ids, Trigger.ExDeathReal)], [new(201, 9.9f, 100)], 0.3);
    tracker.Observe([], [new(201, 9.8f, 100), new(203, 30, 100)], 0.4);
    Assert(state.ExdeathCount == 2 && state.Complete && state.Fault == null);
});
Run("Wrong actor and wrong source cannot trigger", () =>
{
    var ids = Profile(); ids.RequireMatchingStatusSource = true;
    var state = new EncounterState(); var tracker = new ObservationTracker(ids, state);
    tracker.Observe([], [], 0);
    Assert(tracker.Observe([Cast(ids, Trigger.ExDeathReal) with { DataId = 999 }], [], 0.1).Count == 0);
    tracker.Observe([Cast(ids, Trigger.ExDeathReal)], [], 0.2);
    Assert(tracker.Observe([], [new(201, 10, 999)], 0.3).Count == 0);
    Assert(tracker.Observe([], [new(201, 10, 100)], 0.4).SequenceEqual([Trigger.LightningShort]));
});
Run("Preexisting status is not reclassified on load", () =>
{
    var ids = Profile(); var state = new EncounterState(); var tracker = new ObservationTracker(ids, state);
    tracker.Observe([], [new(201, 15, 100)], 0);
    tracker.Observe([Cast(ids, Trigger.ExDeathReal)], [new(201, 14.9f, 100)], 0.1);
    Assert(state.SelectionCount == 0);
});
Run("Missing debuff times out; simultaneous statuses are ambiguous", () =>
{
    var ids = Profile(); ids.DebuffCorrelationSeconds = 0.5f;
    var state = new EncounterState(); var tracker = new ObservationTracker(ids, state);
    tracker.Observe([], [], 0); tracker.Observe([Cast(ids, Trigger.ExDeathReal) with { TotalSeconds = 0 }], [], 0.1);
    tracker.Observe([], [], 0.8); Assert(state.Fault != null);
    state = new(); tracker = new(ids, state); tracker.Observe([], [], 0);
    tracker.Observe([Cast(ids, Trigger.ExDeathReal)], [], 0.1);
    tracker.Observe([], [new(201, 10, 100), new(203, 30, 100)], 0.2); Assert(state.Fault != null);
});
Run("Late opening cast and frame gaps stop live solving", () =>
{
    var ids = Profile(); var state = new EncounterState(); var tracker = new ObservationTracker(ids, state);
    tracker.Observe([Cast(ids, Trigger.ExDeathReal, 2)], [], 0); Assert(state.Fault != null);
    state = new(); tracker = new(ids, state); tracker.Observe([], [], 0);
    tracker.Observe([Cast(ids, Trigger.ExDeathReal)], [], 0.1);
    tracker.Observe([], [new(201, 10, 100)], 2); Assert(state.Fault != null && state.SelectionCount == 0);
});
Run("Complete live snapshot replay including final cues", () =>
{
    var ids = Profile(); var state = new EncounterState(); var tracker = new ObservationTracker(ids, state);
    tracker.Observe([], [], 0);
    tracker.Observe([Cast(ids, Trigger.ExDeathFake)], [], 0.1);
    tracker.Observe([], [new(202, 10, 100)], 0.2);
    tracker.Observe([Cast(ids, Trigger.ExDeathReal)], [new(202, 9.9f, 100)], 0.3);
    tracker.Observe([], [new(202, 9.8f, 100), new(203, 30, 100)], 0.4);
    var time = 0.5;
    foreach (var trigger in new[] { Trigger.InfernoFake, Trigger.TsunamiReal, Trigger.ThunderReal, Trigger.BlizzardFake, Trigger.LastThunderFake, Trigger.LastBlizzardFake })
    {
        Assert(tracker.Observe([Cast(ids, trigger)], [], time).SequenceEqual([trigger])); time += 0.1;
    }
    Equal(state.KefkaLines(false).Select(l => l.Text), ["THUNDER FAKE", "BLIZZARD REAL"]);
    Assert(state.Fault == null && state.Complete);
});
Run("Malformed JSON is preserved; valid profile reload recovers", () =>
{
    var directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "SnappyCallsTests", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(directory);
    var store = new ProfileStore(directory); store.Reload(); Assert(!store.Ready);
    File.WriteAllText(store.Path, "{invalid"); store.Reload(); Assert(!store.Ready && File.ReadAllText(store.Path) == "{invalid");
    File.WriteAllText(store.Path, JsonSerializer.Serialize(Profile(), EncounterIds.JsonOptions)); store.Reload(); Assert(store.Ready);
    // Keep no game/config files; remove only the temporary test file and empty directories we created.
    File.Delete(store.Path); Directory.Delete(directory);
});
MigrationTests.Run(Run);
AnoMechTests.Run(Run);
CompactEchoTests.Run(Run);
RaidCalloutTests.Run(Run);
RealUmadReplayTests.Run(Run);
PresetIntegrationTests.Run(Run);
UltimateTests.Run(Run);
PresetTests.Run(Run);
TimelineTests.Run(Run);
UiLayoutTests.Run(Run);
MixedChannelTests.Run(Run);
LimitCutTests.Run(Run);
AutomaticPracticeTests.Run(Run);
Console.WriteLine($"PASS: {passed} test groups (synthetic and sanitized runtime replays; current game delivery unverified).");

void Run(string name, Action test)
{
    try { test(); passed++; Console.WriteLine("PASS " + name); }
    catch (Exception ex) { Console.Error.WriteLine("FAIL " + name + ": " + ex); Environment.Exit(1); }
}
static void Assert(bool condition) { if (!condition) throw new InvalidOperationException("Assertion failed."); }
static void Equal(IEnumerable<string> actual, IEnumerable<string> expected)
{
    var a = actual.ToArray(); var e = expected.ToArray();
    if (!a.SequenceEqual(e)) throw new InvalidOperationException($"Expected [{string.Join(", ", e)}], got [{string.Join(", ", a)}]");
}
static EncounterIds Profile()
{
    var ids = new EncounterIds { Territories = [1], ExdeathDataIds = [101], ChaosDataIds = [102], KefkaDataIds = [103], LightningStatusIds = [201], DropStatusIds = [202], AccelerationStatusIds = [203] };
    uint next = 301;
    foreach (var trigger in EncounterIds.CastTriggers) ids.Actions[trigger] = [next++];
    return ids;
}
static CastObservation Cast(EncounterIds ids, Trigger trigger, float elapsed = 0) => new(100, ids.Actors(Mechanics.Boss(trigger))[0], ids.Actions[trigger][0], elapsed, 5);
