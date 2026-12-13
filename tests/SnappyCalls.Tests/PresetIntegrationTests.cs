using System.IO.Compression;
using System.Text.Json;
using SnappyCalls.Core;
using SnappyCalls.Core.Presets;
using SnappyCalls.Core.Timeline;

internal static class PresetIntegrationTests
{
    internal static void Run(Action<string, Action> test)
    {
        test("Preset integration: ambiguous phase anchors are rejected instead of choosing a guessed phase", () =>
        {
            var preset = PresetFactory.Clone(PresetFactory.BuiltIns().Single(p => p.EncounterId == "umad"));
            preset.Phases.Add(new() { Id = "another", Name = "Ambiguous phase", StartActionId = 0xC2DC, SourceBaseId = 18475 });
            Check(PresetValidator.Validate(preset).Any(e => e.Contains("ambiguous")));
        });
        test("Preset integration: silent observed-history preview applies custom answer text and never invents future events", () =>
        {
            var preset = PresetFactory.Clone(PresetFactory.BuiltIns().Single(p => p.EncounterId == "umad"));
            preset.Rules.Single(r => r.ResolvedCallId == "ice" && r.ExpectedResult == "Ice - REAL").Text = "ICE PREVIEW";
            var row = new TimelineEvent(1,1,1,"p4",TimelineEventKind.ResolvedCall,0,"Ice - REAL",0,0,null,0,1,CallId:"ice");
            var lines = SilentPresetReplay.Run(preset,[row],false);
            Check(lines.Length == 1 && lines[0].Contains("ICE PREVIEW"));
            Check(SilentPresetReplay.Run(preset,[],true).Single().Contains("No observed events"));
        });
        test("Preset integration: a second fresh AnoMech opener reanchors custom P4 timing without adding default calls", () =>
        {
            var preset = PresetFactory.Clone(PresetFactory.BuiltIns().Single(p => p.EncounterId == "umad"));
            preset.Rules.Add(new() { Id = "timed-test", PhaseId = "p4", Label = "Test", Trigger = PresetTriggerKind.Timeline, AtSeconds = 1, Text = "Custom test" });
            var engine = new CustomTimelineEngine();
            var first = new TimelineEvent(1,0,0,"",TimelineEventKind.CastStart,0xC2DC,"Kefka Says",18475,1,null,5,1);
            Check(engine.Evaluate(preset,[first],0,false).Count == 0);
            Check(engine.Evaluate(preset,[],1,false).Count == 1);
            var second = first with { Sequence = 2, TimeSincePull = 10, Occurrence = 2 };
            Check(CustomTimelineLifecycle.NeedsPracticeRestart(true,engine.PhaseAnchored,[second]));
            Check(!CustomTimelineLifecycle.NeedsPracticeRestart(false,engine.PhaseAnchored,[second]));
            engine.Reset();
            Check(engine.Evaluate(preset,[second],10,false).Count == 0);
            Check(engine.Evaluate(preset,[],11,false).Count == 1);
            Check(engine.Evaluate(preset,[],11.1,false).Count == 0);
        });
        test("Preset integration: all real UMAD captures retain exactly the same six answers under the default preset", () =>
        {
            var preset = PresetFactory.BuiltIns().Single(p => p.EncounterId == "umad");
            for(int run = 1; run <= 3; run++)
            {
                var calls = Calls(run); var projected = PresetCalloutProjection.Apply(preset, calls);
                Check(projected.Count == 6 && projected.Select(c => c.Text).SequenceEqual(calls.Select(c => c.Text)));
                Check(projected.Select(c => c.Key).SequenceEqual(calls.Select(c => c.Key)));
                Check(projected.All(c => c.OriginalText == c.Text && c.Output == (c.Key == "tsunami" ? PresetOutput.Party : c.Key == "inferno" ? PresetOutput.Shout : PresetOutput.Yell)));
            }
        });
        test("Preset integration: exact Ice REAL wording changes only that resolved variant", () =>
        {
            var preset = PresetFactory.Clone(PresetFactory.BuiltIns().Single(p => p.EncounterId == "umad"));
            preset.Rules.Single(r => r.ResolvedCallId == "ice" && r.ExpectedResult == "Ice - REAL").Text = "ICE TEST - REAL";
            var real = PresetCalloutProjection.Apply(preset, Calls(1));
            var fake = PresetCalloutProjection.Apply(preset, Calls(3));
            Check(real.Count == 6 && real.Single(c => c.Key == "ice").Text == "ICE TEST - REAL");
            Check(real.Single(c => c.Key == "ice").OriginalText == "Ice - REAL");
            Check(fake.Single(c => c.Key == "ice").Text == "Ice - FAKE");
            Check(real.Count(c => c.Text != c.OriginalText) == 1);
        });
        test("Preset integration: a muted preset phase changes output only, not the solver's six-key state", () =>
        {
            var preset = PresetFactory.Clone(PresetFactory.BuiltIns().Single(p => p.EncounterId == "umad"));
            preset.Phases.Single().Enabled = false;
            var solver = new RaidCalloutSolver(); var observed = Load(1).Frames.SelectMany(solver.Observe).ToArray();
            Check(solver.CalloutCount == 6 && PresetCalloutProjection.Apply(preset, observed).Count == 0);
        });
        test("Preset integration: import-requested Party cannot bypass global Echo or private rule output", () =>
        {
            foreach(var route in Enum.GetValues<PresetOutput>()) Check(!PresetOutputPolicy.UseParty(route, false));
            Check(!PresetOutputPolicy.UseParty(PresetOutput.Echo, true));
            Check(PresetOutputPolicy.UseParty(PresetOutput.Inherit, true));
            Check(PresetOutputPolicy.UseParty(PresetOutput.Party, true));
            Check(!PresetOutputPolicy.UseParty((PresetOutput)999, true));
        });
        test("Preset integration: queued call keeps its original selector and preferred channel", () =>
        {
            var outbox = new RaidChatOutbox();
            outbox.Enqueue([new("ice", "ICE TEST - REAL", 4, PresetOutput.Echo, "Ice - REAL")], false);
            var message = outbox.Take(4);
            Check(message?.OriginalText == "Ice - REAL" && message.Output == PresetOutput.Echo && message.Key == "ice");
        });
        test("Preset integration: one native budget prevents competing source sends and preserves critical priority", () =>
        {
            var budget = new PartyDispatchBudget();
            Check(budget.Available(10)); budget.Committed(10);
            Check(!budget.Available(10) && !budget.Available(11) && budget.Available(11.11));
            Check(!budget.Available(double.NaN));
            Check(!PresetOutputPolicy.CanFlushCustom(true, true));
            Check(!PresetOutputPolicy.CanFlushCustom(false, false));
            Check(PresetOutputPolicy.CanFlushCustom(true, false));
            var primary = new RaidChatOutbox(); var custom = new RaidChatOutbox();
            primary.Enqueue([new("thunder", "Thunder - REAL", 0), new("ice", "Ice - REAL", 0)], false);
            custom.Enqueue([new("extra1", "Extra one", 0), new("extra2", "Extra two", 0)], false);
            var order = new List<string>(); var gate = new PartyDispatchBudget();
            for(int i=0;i<80;i++)
            {
                double now=i*.05;
                if(gate.Available(now) && primary.Take(now) is { } known) { order.Add(known.Key);gate.Committed(now); }
                if(PresetOutputPolicy.CanFlushCustom(true, primary.Count>0) && gate.Available(now) && custom.Take(now) is { } other)
                { order.Add(other.Key);gate.Committed(now); }
            }
            Check(order.Take(2).SequenceEqual(new[] { "thunder", "ice" }));
            Check(order.Distinct().Count() == order.Count);
            Check(custom.ExpiredCount == 1);
        });
    }
    private static RaidCallout[] Calls(int run) { var solver = new RaidCalloutSolver(); return Load(run).Frames.SelectMany(solver.Observe).ToArray(); }
    private static CombatRecording Load(int run)
    {
        using var stream = new GZipStream(File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"umad-real-p4-{run}.json.gz")), CompressionMode.Decompress);
        return JsonSerializer.Deserialize<CombatRecording>(stream)!;
    }
    private static void Check(bool value) { if(!value) throw new InvalidOperationException("Preset integration assertion failed."); }
}
