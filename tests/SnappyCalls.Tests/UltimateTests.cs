using SnappyCalls.Core;

internal static class UltimateTests
{
    internal static void Run(Action<string, Action> test)
    {
        test("Call selection: master, encounter, phase and individual-call switches have independent scope", () =>
        {
            var phases = new HashSet<string>(); var calls = new HashSet<string>();
            Check(CalloutSelection.Allows(true, true, phases, calls, "tea", "p1", "cascade"));
            Check(!CalloutSelection.Allows(false, true, phases, calls, "tea", "p1", "cascade"));
            Check(!CalloutSelection.Allows(true, false, phases, calls, "tea", "p1", "cascade"));
            phases.Add("tea/p1");
            Check(!CalloutSelection.Allows(true, true, phases, calls, "tea", "p1", "cascade"));
            Check(CalloutSelection.Allows(true, true, phases, calls, "tea", "p4", "ordained-punishment"));
            Check(CalloutSelection.Allows(true, true, phases, calls, "fru", "p1", "burnished-glory"));
            phases.Clear(); calls.Add("tea/cascade");
            Check(!CalloutSelection.Allows(true, true, phases, calls, "tea", "p1", "cascade"));
            Check(CalloutSelection.Allows(true, true, phases, calls, "tea", "p2", "whirlwind"));
        });
        test("Call selection: muted earlier phase still advances observation and cannot replay a stale call when unmuted", () =>
        {
            var observer = new UltimateCastObserver(UltimateCatalog.Find("tea")!);
            var phases = new HashSet<string> { "tea/p1" }; var disabled = new HashSet<string>();
            var first = observer.Observe(Frame(887, 0, Actor(18470, 0x2C47)));
            Check(first.Count == 1 && observer.CurrentPhaseId == "p1");
            Check(first.Where(c => CalloutSelection.Allows(true, true, phases, disabled, c.EncounterId, c.PhaseId, c.CallId)).Count() == 0);
            phases.Clear();
            Check(observer.Observe(Frame(887, .1, Actor(18470, 0x2C47, elapsed: .1f))).Count == 0);
            var later = observer.Observe(Frame(887, 10, Actor(18577, 0x2C55)));
            Check(later.Count == 1 && observer.CurrentPhaseId == "p4");
            Check(later.Where(c => CalloutSelection.Allows(true, true, phases, disabled, c.EncounterId, c.PhaseId, c.CallId)).Single().CallId == "ordained-punishment");
        });
        test("Ultimate catalog: seven distinct reviewed territories and stable module IDs", () =>
        {
            Check(UltimateCatalog.Encounters.Count == 7);
            Equal(UltimateCatalog.Encounters.Select(e => e.Id), ["ucob", "uwu", "tea", "dsr", "top", "fru", "umad"]);
            Check(UltimateCatalog.Encounters.Select(e => e.Territory).Distinct().Count() == 7);
            Check(UltimateCatalog.Find("TEA")?.Territory == 887);
            Check(UltimateCatalog.ForTerritory(1363)?.Id == "umad");
            Check(UltimateCatalog.ForTerritory(1) == null);
        });
        test("Ultimate catalog: every advertised phase has implemented calls and pinned provenance", () =>
        {
            foreach(var encounter in UltimateCatalog.Encounters)
            {
                Check(encounter.Calls.Count > 0);
                Check(encounter.Calls.Select(c => c.Id).Distinct().Count() == encounter.Calls.Count);
                Check(encounter.Phases.Select(p => p.Id).Distinct().Count() == encounter.Phases.Count);
                Check(encounter.Phases.All(p => encounter.Calls.Any(c => c.PhaseId == p.Id)));
                foreach(var call in encounter.Calls)
                {
                    Check(encounter.Phases.Any(p => p.Id == call.PhaseId));
                    Check(call.Text.Length > 0 && !call.Text.Contains("SnappyCalls") && !call.Text.Contains("SnazzyReworked"));
                    Check(Uri.IsWellFormedUriString(call.SourceUrl, UriKind.Absolute));
                    Check(Uri.IsWellFormedUriString(call.ActorSourceUrl, UriKind.Absolute));
                    if(encounter.Kind == UltimateModuleKind.CastPack)
                    {
                        Check(call.ActionIds.Length > 0 && call.ActionIds.All(id => id != 0));
                        Check(call.ActorBaseIds.Length > 0 && call.ActorBaseIds.All(id => id != 0));
                        Check(call.ActorSourceUrl.Contains("e1da3f58d13b0da1ebfe8b4d96495bf40f382e26"));
                    }
                }
                var mappings = encounter.Calls.SelectMany(c => c.ActionIds.SelectMany(action => c.ActorBaseIds.Select(actor => (action, actor)))).ToArray();
                Check(mappings.Distinct().Count() == mappings.Length);
            }
        });
        test("Ultimate catalog: all basic ID pairs produce the exact scoped call on fresh observation", () =>
        {
            foreach(var encounter in UltimateCatalog.Encounters.Where(e => e.Kind == UltimateModuleKind.CastPack))
            foreach(var call in encounter.Calls)
            foreach(var action in call.ActionIds)
            foreach(var actor in call.ActorBaseIds)
            {
                var observer = new UltimateCastObserver(encounter);
                var result = observer.Observe(Frame(encounter.Territory, 0, Actor(action, actor)));
                Check(result.Count == 1 && result[0].CallId == call.Id && result[0].Text == call.Text);
                Check(result[0].EncounterId == encounter.Id && result[0].PhaseId == call.PhaseId);
                Check(observer.CurrentPhaseId == call.PhaseId);
            }
        });
        test("Ultimate casts: same action on the wrong actor or territory cannot call", () =>
        {
            var tea = UltimateCatalog.Find("tea")!; var observer = new UltimateCastObserver(tea);
            Check(observer.Observe(Frame(tea.Territory, 0, Actor(18470, 1))).Count == 0);
            Check(observer.Observe(Frame(777, 1, Actor(18470, 0x2C47))).Count == 0);
            Check(observer.Observe(Frame(tea.Territory, 2, Actor(18470, 0x2C47))).Count == 1);
        });
        test("Ultimate casts: repeated snapshots and changed elapsed time do not duplicate calls", () =>
        {
            var tea = UltimateCatalog.Find("tea")!; var observer = new UltimateCastObserver(tea);
            Check(observer.Observe(Frame(887, 0, Actor(18470, 0x2C47))).Count == 1);
            Check(observer.Observe(Frame(887, .05, Actor(18470, 0x2C47, elapsed: .05f))).Count == 0);
            Check(observer.Observe(Frame(887, .5, Actor(18470, 0x2C47, elapsed: .5f))).Count == 0);
            Check(observer.Observe(Frame(887, .5, Actor(18470, 0x2C47, elapsed: .5f))).Count == 0);
        });
        test("Ultimate casts: a later recast is announced again without reusing an old pending call", () =>
        {
            var observer = new UltimateCastObserver(UltimateCatalog.Find("tea")!);
            Check(observer.Observe(Frame(887, 0, Actor(18470, 0x2C47))).Count == 1);
            observer.Observe(Frame(887, 1, Actor(18470, 0x2C47, elapsed: 1)));
            observer.Observe(Frame(887, 5, Actor(0, 0x2C47)));
            Check(observer.Observe(Frame(887, 10, Actor(18470, 0x2C47))).Count == 1);
        });
        test("Ultimate casts: elapsed rewind identifies a new cast of the same action", () =>
        {
            var observer = new UltimateCastObserver(UltimateCatalog.Find("tea")!);
            Check(observer.Observe(Frame(887, 0, Actor(18470, 0x2C47))).Count == 1);
            observer.Observe(Frame(887, 3, Actor(18470, 0x2C47, elapsed: 3)));
            Check(observer.Observe(Frame(887, 4, Actor(18470, 0x2C47))).Count == 1);
        });
        test("Ultimate casts: two DSR eyes in one onset window produce one raidwide call", () =>
        {
            var observer = new UltimateCastObserver(UltimateCatalog.Find("dsr")!);
            Check(observer.Observe(Frame(968, 0, Actor(26813, 0x3141, 100), Actor(26813, 0x3142, 101))).Count == 1);
            observer.Reset();
            Check(observer.Observe(Frame(968, 0, Actor(26813, 0x3141, 100))).Count == 1);
            Check(observer.Observe(Frame(968, .05, Actor(26813, 0x3141, 100, .05f), Actor(26813, 0x3142, 101))).Count == 0);
        });
        test("Ultimate casts: activation during an existing cast cannot produce a stale instruction", () =>
        {
            var observer = new UltimateCastObserver(UltimateCatalog.Find("tea")!);
            Check(observer.Observe(Frame(887, 0, Actor(18470, 0x2C47, elapsed: 2))).Count == 0);
            Check(observer.Issue != null && observer.CurrentPhaseId == null);
            Check(observer.Observe(Frame(887, .05, Actor(18470, 0x2C47, elapsed: 2.05f))).Count == 0);
        });
        test("Ultimate casts: invalid, instant and almost-finished casts are omitted", () =>
        {
            foreach(var actor in new[] { Actor(18470, 0x2C47, elapsed: float.NaN), Actor(18470, 0x2C47, total: float.PositiveInfinity),
                Actor(18470, 0x2C47, elapsed: -.1f), Actor(18470, 0x2C47, total: 0), Actor(18470, 0x2C47, total: .5f) })
                Check(new UltimateCastObserver(UltimateCatalog.Find("tea")!).Observe(Frame(887, 0, actor)).Count == 0);
        });
        test("Ultimate casts: combat exit and reset clear phase and onset history", () =>
        {
            var observer = new UltimateCastObserver(UltimateCatalog.Find("tea")!);
            Check(observer.Observe(Frame(887, 10, Actor(18470, 0x2C47))).Count == 1);
            Check(observer.Observe(Frame(887, 11, Actor(18470, 0x2C47)) with { InCombat = false }).Count == 0);
            Check(observer.CurrentPhaseId == null);
            Check(observer.Observe(Frame(887, 0, Actor(18470, 0x2C47))).Count == 1);
            observer.Reset(); Check(observer.CurrentPhaseId == null);
            Check(observer.Observe(Frame(887, 0, Actor(18470, 0x2C47))).Count == 1);
        });
        test("Ultimate casts: UCOB reused tankbusters stay explicitly shared rather than guessing phase", () =>
        {
            var observer = new UltimateCastObserver(UltimateCatalog.Find("ucob")!);
            var calls = observer.Observe(Frame(733, 0, Actor(9897, 0x1FDF)));
            Check(calls.Single().PhaseId == "shared" && observer.CurrentPhaseId == "shared");
        });
        test("Ultimate casts: dedicated UMAD solver cannot accidentally run as a generic cast pack", () =>
        {
            var umad = UltimateCatalog.Find("umad")!;
            Equal(umad.Calls.Select(c => c.Id), ["gaze:0", "gaze:1", "inferno", "tsunami", "thunder", "ice"]);
            Check(umad.Phases.Single().Id == "p4");
            try { _ = new UltimateCastObserver(umad); throw new InvalidOperationException("Dedicated solver was not rejected."); }
            catch(ArgumentException) { }
        });
        test("Ultimate casts: ambiguous entity lists do not emit and unbounded snapshots are rejected", () =>
        {
            var observer = new UltimateCastObserver(UltimateCatalog.Find("tea")!);
            Check(observer.Observe(Frame(887, 0, Actor(18470, 0x2C47), Actor(18470, 0x2C47))).Count == 0);
            Check(observer.Observe(Frame(887, 0, Enumerable.Range(1,65).Select(i => Actor(18470, 0x2C47, (uint)i)).ToArray())).Count == 0);
        });
        test("Party queue: clear resets the time origin for the next practice exercise", () =>
        {
            var outbox = new RaidChatOutbox();
            outbox.Enqueue([new("thunder", "Thunder - REAL", 100)], false);
            Check(outbox.Take(100)?.Text == "Thunder - REAL");
            outbox.Clear();
            outbox.Enqueue([new("gaze:0", "[1st] Gaze - Look", 1)], false);
            var message = outbox.Take(1);
            Check(message?.Text == "[1st] Gaze - Look" && message.Key == "gaze:0");
        });
        test("Party queue: native fallback drains each fresh pending call once with metadata and expires old calls", () =>
        {
            var outbox = new RaidChatOutbox();
            outbox.Enqueue([new("old", "Old call", 0)], false);
            outbox.Enqueue([new("thunder", "Thunder - REAL", 4), new("ice", "Ice - FAKE", 4)], true);
            var current = outbox.Take(4);
            Check(current?.Key == "thunder" && current.ObservedAtSeconds == 4);
            var pending = outbox.DrainValid(4.05);
            Check(pending.Count == 2 && pending[0].Key == "ice" && pending[0].Text == "Ice - FAKE");
            Check(pending[0].ObservedAtSeconds == 4 && pending[1].Text == "--------------" && pending[1].Key == "");
            Check(outbox.Count == 0 && outbox.DrainValid(4.1).Count == 0);
            outbox.Enqueue([new("fresh", "Fresh call", 0)], false);
            Check(outbox.Take(0)?.Key == "fresh");
        });
    }

    private static ActorSnapshot Actor(uint action, uint actor, uint entity = 100, float elapsed = 0, float total = 5)
        => new(entity, actor, action, elapsed, total, []);
    private static CombatSnapshot Frame(uint territory, double time, params ActorSnapshot[] actors)
        => new(time, territory, true, 1, actors, [], []);
    private static void Check(bool condition) { if(!condition) throw new InvalidOperationException("Ultimate assertion failed."); }
    private static void Equal(IEnumerable<string> actual, IEnumerable<string> expected)
        => Check(actual.SequenceEqual(expected));
}
