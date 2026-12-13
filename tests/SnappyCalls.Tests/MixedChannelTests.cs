using System.IO.Compression;
using System.Text.Json;
using SnappyCalls.Core;
using SnappyCalls.Core.Presets;
using SnappyCalls.Core.Timeline;

internal static class MixedChannelTests
{
    internal static void Run(Action<string, Action> test)
    {
        test("UMAD migration: selected custom text and mute flags survive route update and JSON roundtrip", () =>
        {
            var profile = PresetFactory.Clone(PresetFactory.BuiltIns().Single(p => p.EncounterId == "umad"));
            foreach (var rule in profile.Rules) rule.Output = PresetOutput.Echo;
            profile.Rules[0].Text = "Custom {default}"; profile.Rules[0].Enabled = false;
            var expected = PresetFactory.Copy(profile);
            foreach (var rule in expected.Rules)
                rule.Output = rule.ResolvedCallId == "tsunami" ? PresetOutput.Party : rule.ResolvedCallId == "inferno" ? PresetOutput.Shout : PresetOutput.Yell;
            Check(PresetFactory.ApplyUmadChannelLayout(profile));
            Check(!PresetFactory.ApplyUmadChannelLayout(profile));
            Check(PresetCodec.Export(profile) == PresetCodec.Export(expected));
            var imported = PresetCodec.Import(PresetCodec.Export(profile));
            Check(imported.Rules.Select(r => (r.Text, r.Enabled, r.Output)).SequenceEqual(expected.Rules.Select(r => (r.Text, r.Enabled, r.Output))));
        });
        test("UMAD migration: unrelated fights and custom event rules retain their destinations", () =>
        {
            var other = PresetFactory.Clone(PresetFactory.BuiltIns().First(p => p.EncounterId != "umad"));
            var before = PresetCodec.Export(other);
            Check(!PresetFactory.ApplyUmadChannelLayout(other) && PresetCodec.Export(other) == before);
            var profile = PresetFactory.Clone(PresetFactory.BuiltIns().Single(p => p.EncounterId == "umad"));
            var custom = new PresetRule { Id = "custom", PhaseId = "p4", Label = "Custom cast", Trigger = PresetTriggerKind.CastStart, ActionId = 49884, Text = "Custom cast", Output = PresetOutput.Party };
            profile.Rules.Add(custom);
            PresetFactory.ApplyUmadChannelLayout(profile);
            Check(custom.Output == PresetOutput.Party);
        });
        test("Channels: global Echo and public permission cap every rule including imported Shout/Yell", () =>
        {
            foreach (var route in Enum.GetValues<PresetOutput>())
            {
                Check(!PresetOutputPolicy.UseParty(route, false, false));
                Check(!PresetOutputPolicy.UseParty(route, false, true));
            }
            foreach (var route in new[] { PresetOutput.Shout, PresetOutput.Yell })
            {
                Check(!PresetOutputPolicy.UseParty(route, true, false));
                Check(PresetOutputPolicy.UseParty(route, true, true));
            }
            Check(!PresetOutputPolicy.UseParty(PresetOutput.Echo, true, true));
            Check(!PresetOutputPolicy.UseParty((PresetOutput)99, true, true));
        });
        test("Channels: only exact plain messages reach the fixed /p /yell /shout commands", () =>
        {
            Check(PresetOutputPolicy.ChatCommand(PresetOutput.Party, "Look Away") == "/p Look Away");
            Check(PresetOutputPolicy.ChatCommand(PresetOutput.Inherit, "Look Away") == "/p Look Away");
            Check(PresetOutputPolicy.ChatCommand(PresetOutput.Shout, "Inferno is PUDDLE OUT 1") == "/shout Inferno is PUDDLE OUT 1");
            Check(PresetOutputPolicy.ChatCommand(PresetOutput.Yell, "FAKE Ice (Cones)") == "/yell FAKE Ice (Cones)");
            foreach (var route in new[] { PresetOutput.Echo, (PresetOutput)99 }) Reject(() => PresetOutputPolicy.ChatCommand(route, "x"));
            Reject(() => PresetOutputPolicy.ChatCommand(PresetOutput.Shout, "/shout injected"));
            Reject(() => PresetOutputPolicy.ChatCommand(PresetOutput.Yell, "one\ntwo"));
        });
        test("Channels: public destination and observed set survive JSON projection and paced queueing", () =>
        {
            var profile = PresetCodec.Import(PresetCodec.Export(PresetFactory.MixedChannelUmad()));
            var call = PresetCalloutProjection.Apply(profile, [new("inferno", "Inferno - AOE (MOVE)", 1, SetNumber: 2)]).Single();
            Check(call.Text == "Inferno is PUDDLE OUT 2" && call.Output == PresetOutput.Shout && call.SetNumber == 2);
            var queue = new RaidChatOutbox(); queue.Enqueue([call], true);
            var message = queue.Take(1)!;
            Check(message.Output == PresetOutput.Shout && message.SetNumber == 2 && message.OriginalText == "Inferno - AOE (MOVE)");
            Check(queue.Take(1.1) == null);
            Check(queue.Take(2.2)?.Output == PresetOutput.Shout);
        });
        test("UMAD style: all real captures keep six unique early calls with dynamic Chaos set numbering", () =>
        {
            for (var run = 1; run <= 3; run++)
            {
                var solver = new RaidCalloutSolver(); var capture = Load(run);
                var original = capture.Frames.SelectMany(solver.Observe).ToArray();
                var profile = PresetFactory.MixedChannelUmad();
                var calls = PresetCalloutProjection.Apply(profile, original);
                Check(calls.Count == 6 && calls.Select(c => c.Key).Distinct().Count() == 6);
                Check(calls.Select(c => c.ObservedAtSeconds).SequenceEqual(original.Select(c => c.ObservedAtSeconds)));
                var chaos = calls.Where(c => c.Key is "inferno" or "tsunami").ToArray();
                Check(chaos.Select(c => c.SetNumber).SequenceEqual(new[] { 1, 2 }));
                Check(chaos[0].Text.EndsWith(" 1") && chaos[1].Text.EndsWith(" 2"));
                Check(calls.Single(c => c.Key == "inferno").Output == PresetOutput.Shout);
                Check(calls.Single(c => c.Key == "tsunami").Output == PresetOutput.Party);
                Check(calls.Where(c => c.Key is "thunder" or "ice").All(c => c.Output == PresetOutput.Yell));
                Check(calls.Where(c => c.Key.StartsWith("gaze:")).All(c => c.Text == c.OriginalText && c.Output == PresetOutput.Yell));
                Check(run == 3 ? chaos[0].Key == "tsunami" : chaos[0].Key == "inferno");
            }
        });
        test("UMAD style: missing set context suppresses its template rather than inventing a number", () =>
        {
            Check(PresetResolver.Render("Call {set}", "test") == null);
            Check(PresetResolver.Render("Call {set}", "test", 2) == "Call 2");
            var profile = PresetFactory.MixedChannelUmad();
            Check(!PresetResolver.Resolve(profile, "inferno", "Inferno - AOE (MOVE)", 1).Enabled);
            var invalid = PresetFactory.Clone(PresetFactory.BuiltIns().First(p => p.EncounterId != "umad"));
            invalid.Rules[0].Text = "{set}"; Check(PresetValidator.Validate(invalid).Count > 0);
            profile.Rules.First(r => r.ResolvedCallId == "ice").Text = "{set}";
            Check(PresetValidator.Validate(profile).Count > 0);
        });
        test("UMAD style: silent timeline preview retains observed set and public preferences never send", () =>
        {
            var row = new TimelineEvent(1, 1, 1, "p4", TimelineEventKind.ResolvedCall, 0,
                "Tsunami - Donut (STAY)", 0, 0, null, 0, 1, CallId: "tsunami", SetNumber: 2);
            var result = SilentPresetReplay.Run(PresetFactory.MixedChannelUmad(), [row], true);
            Check(result.Length == 1 && result[0].Contains("Tsunami is DONUT IN 2"));
        });
        test("UMAD style: separators and all three shared destinations retain final-cast lead", () =>
        {
            for (var run = 1; run <= 3; run++)
            {
                var recording = Load(run); var solver = new RaidCalloutSolver();
                var queue = new RaidChatOutbox(); var budget = new PartyDispatchBudget();
                var preset = PresetFactory.MixedChannelUmad();
                var sent = new List<(double At, QueuedRaidMessage Message)>();
                foreach (var frame in recording.Frames)
                {
                    queue.Enqueue(PresetCalloutProjection.Apply(preset, solver.Observe(frame)), true);
                    if (budget.Available(frame.TimeSeconds) && queue.Take(frame.TimeSeconds) is { } message)
                    { sent.Add((frame.TimeSeconds, message)); budget.Committed(frame.TimeSeconds); }
                }
                var calls = sent.Where(x => x.Message.Key.Length > 0).ToArray();
                Check(calls.Length == 6 && calls.Select(c => c.Message.Key).Distinct().Count() == 6 && queue.ExpiredCount == 0);
                var release = recording.Frames.First(f => f.Actors.Any(a => a.ActionId == 0xBAA5));
                var actor = release.Actors.First(a => a.ActionId == 0xBAA5);
                var end = release.TimeSeconds + actor.TotalSeconds - actor.ElapsedSeconds;
                Check(end - calls.Single(c => c.Message.Key == "thunder").At > 6.6);
                Check(end - calls.Single(c => c.Message.Key == "ice").At > 5.4);
                Check(calls.All(c => c.At - c.Message.ObservedAtSeconds < 1.21));
            }
        });
    }

    private static CombatRecording Load(int run)
    {
        using var stream = new GZipStream(File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"umad-real-p4-{run}.json.gz")), CompressionMode.Decompress);
        return JsonSerializer.Deserialize<CombatRecording>(stream)!;
    }
    private static void Reject(Action work)
    {
        try { work(); } catch (InvalidOperationException) { return; }
        throw new Exception("Expected rejected channel or message");
    }
    private static void Check(bool value) { if (!value) throw new Exception("Mixed channel assertion failed"); }
}
