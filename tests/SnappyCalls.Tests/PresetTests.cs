using System.Text;
using SnappyCalls.Core.Presets;

internal static class PresetTests
{
    internal static void Run(Action<string, Action> test)
    {
        test("Presets: generated built-ins preserve all existing answers and contain twelve UMAD outcome variants", () =>
        {
            var profiles = PresetFactory.BuiltIns();
            Check(profiles.Count == 7 && profiles.All(p => p.IsBuiltIn));
            Check(profiles.Sum(p => p.Rules.Count) == 62);
            var umad = profiles.Single(p => p.EncounterId == "umad");
            Check(umad.Rules.Count == 12);
            Check(umad.Phases.Single().StartActionId == 0xC2DC && umad.Phases.Single().SourceBaseId == 18475);
            foreach(var p in profiles)
            foreach(var r in p.Rules)
            {
                var original = r.ExpectedResult ?? r.Label;
                var answer = PresetResolver.Resolve(p, r.ResolvedCallId, original, 1);
                Check(answer.Enabled && answer.Text == original && answer.Output == PresetOutput.Inherit);
            }
        });
        test("Presets: cloning and staging copy never mutate built-ins or each other", () =>
        {
            var builtin = PresetFactory.BuiltIns()[0];
            var staged = PresetFactory.Copy(builtin); var clone = PresetFactory.Clone(builtin);
            Check(staged.Id == builtin.Id && !clone.IsBuiltIn && clone.Id != builtin.Id);
            clone.Rules[0].Text = "Changed"; staged.Phases[0].Enabled = false;
            Check(builtin.Rules[0].Text == "{default}" && builtin.Phases[0].Enabled);
            Check(PresetFactory.BuiltIns()[0].Rules[0].Text == "{default}");
        });
        test("Presets: portable imports always receive a new user identity", () =>
        {
            var json = PresetCodec.Export(PresetFactory.BuiltIns()[0]);
            var a = PresetCodec.Import(json); var b = PresetCodec.Import(json);
            Check(!a.IsBuiltIn && !b.IsBuiltIn && a.Id != b.Id && a.EncounterId == "ucob");
            Check(a.Rules.Count == 8 && a.TerritoryId == 733);
        });
        test("Presets: schema, unknown properties, duplicate JSON names and unknown enums are rejected", () =>
        {
            var json = PresetCodec.Export(Sample());
            Reject(() => PresetCodec.Import(json.Replace("\"Version\": 1", "\"Version\": 2")));
            Reject(() => PresetCodec.Import(json.Replace("\"Version\": 1", "\"Version\": \"1\"")));
            Reject(() => PresetCodec.Import(json.Replace("\"Version\": 1,", "")));
            Reject(() => PresetCodec.Import(json.Replace("\"Version\": 1,", "\"Version\": 1, \"Version\": 1,")));
            Reject(() => PresetCodec.Import(json.Replace("\"Version\": 1,", "\"Version\": 1, \"$type\": \"Any.Code\",")));
            Reject(() => PresetCodec.Import(json.Replace("\"ExtremeTrial\"", "\"Bogus\"")));
            Reject(() => PresetCodec.Import(json.Replace("\"ExtremeTrial\"", "1")));
            Reject(() => PresetCodec.Import("null"));
        });
        test("Presets: oversized UTF8 import and nested malformed documents fail before persistence", () =>
        {
            Reject(() => PresetCodec.Import(new string('x', PresetCodec.MaximumBytes + 1)));
            Reject(() => PresetCodec.Import(new string('[', 20) + "0" + new string(']', 20)));
            var p = Sample(); p.Phases = null!; Reject(() => PresetCodec.Export(p));
            Reject(() => PresetCodec.Import(PresetCodec.Export(Sample()).Replace("\"Rules\": [", "\"Rules\": [" + string.Concat(Enumerable.Repeat("{},", 513)))));
            p = Sample(); p.Rules[0].ResolvedCallId = null!; Check(PresetValidator.Validate(p).Count == 0);
            p.Rules[0].Trigger = PresetTriggerKind.ResolvedCall; Reject(() => PresetCodec.Export(p));
        });
        test("Presets: command text, control lines, unsupported tokens and UTF8 overflow cannot be sent", () =>
        {
            foreach(var text in new[] { "/p wrong", "\nWrong", "line\u2028break", "{player}", "{default}{bad}", new string('火', 120) })
            { var p = Sample(); p.Rules[0].Text = text; Reject(() => PresetCodec.Export(p)); }
            Check(PresetResolver.Render("Ready: {default}", "Spread") == "Ready: Spread");
            Check(PresetResolver.Render("{default}{default}", new string('a', 200)) == null);
            Check(PresetResolver.Render("Safe", "/p nope") == null);
        });
        test("Presets: exact outcome selection overrides only its answer and permits intentional per-result muting", () =>
        {
            var p = PresetFactory.Clone(PresetFactory.BuiltIns().Single(p => p.EncounterId == "umad"));
            var fake = p.Rules.Single(r => r.ExpectedResult == "Ice - FAKE");
            fake.Text = "ICE - Fake"; fake.Output = PresetOutput.Party;
            var answer = PresetResolver.Resolve(p, "ice", "Ice - FAKE", 102);
            Check(answer.Enabled && answer.Text == "ICE - Fake" && answer.Output == PresetOutput.Party);
            Check(PresetResolver.Resolve(p, "ice", "Ice - REAL", 102).Text == "Ice - REAL");
            fake.Enabled = false; Check(!PresetResolver.Resolve(p, "ice", "Ice - FAKE", 102).Enabled);
            Check(PresetResolver.Resolve(p, "unmatched", "Original", 102).Text == "Original");
        });
        test("Presets: exact selectors beat generic selectors and phase mute applies without changing answers", () =>
        {
            var p = PresetFactory.Clone(PresetFactory.BuiltIns().Single(p => p.EncounterId == "umad"));
            p.Rules.Add(new() { Id = "ice-generic", PhaseId = "p4", Label = "Ice fallback", Trigger = PresetTriggerKind.ResolvedCall,
                ResolvedCallId = "ice", Text = "Fallback" });
            PresetValidator.ValidateOrThrow(p);
            Check(PresetResolver.Resolve(p, "ice", "Ice - REAL", 1).Text == "Ice - REAL");
            Check(PresetResolver.Resolve(p, "ice", "Ice - unknown", 1).Text == "Fallback");
            p.Phases[0].Enabled = false; Check(!PresetResolver.Resolve(p, "ice", "Ice - REAL", 1).Enabled);
            Check(!PresetResolver.Resolve(p, "ice", "Ice - unknown", 1).Enabled);
            p.Rules.Clear(); Check(!PresetResolver.Resolve(p, "ice", "Ice - REAL", 1).Enabled);
        });
        test("Presets: duplicate IDs, selectors, unknown phase references and missing cast actors are rejected", () =>
        {
            var p = Sample(); p.Rules.Add(new() { Id = p.Rules[0].Id, PhaseId = "p1", ActionId = 1, SourceBaseId = 1 }); Reject(() => PresetCodec.Export(p));
            p = Sample(); p.Rules[0].PhaseId = "missing"; Reject(() => PresetCodec.Export(p));
            p = Sample(); p.Rules[0].SourceBaseId = 0; Reject(() => PresetCodec.Export(p));
            p = PresetFactory.Clone(PresetFactory.BuiltIns()[0]); p.Rules.Add(PresetFactory.Copy(p).Rules[0]); Reject(() => PresetCodec.Export(p));
            p = Sample(); p.Id = "../../bad"; Reject(() => PresetCodec.Export(p));
        });
        test("Presets: timeline offsets are explicit and later custom phases require an observed anchor", () =>
        {
            var p = Sample(); var r = p.Rules[0]; r.OffsetSeconds = -1; Reject(() => PresetCodec.Export(p));
            r.Trigger = PresetTriggerKind.Timeline; r.AtSeconds = 10; r.OffsetSeconds = -5; PresetValidator.ValidateOrThrow(p);
            r.OffsetSeconds = -11; Reject(() => PresetCodec.Export(p));
            r.OffsetSeconds = double.NaN; Reject(() => PresetCodec.Export(p));
            r.OffsetSeconds = 0; p.Phases.Add(new() { Id = "p2", Name = "Second phase" }); r.PhaseId = "p2";
            Reject(() => PresetCodec.Export(p));
            p.Phases[1].StartActionId = 123; p.Phases[1].SourceBaseId = 456; PresetValidator.ValidateOrThrow(p);
        });
        test("Presets: store is atomic, keeps previous backup and refuses invalid replacement", () => InDirectory(directory =>
        {
            var store = new PresetStore(directory); Check(store.Load().Count == 0);
            var p = Sample(); store.Save([p]); var first = File.ReadAllText(store.FilePath);
            p.Name = "Changed"; store.Save([p]); Check(File.ReadAllText(store.FilePath + ".bak") == first);
            p.Name = "Third"; store.Save([p]); Check(store.Load().Single().Name == "Third");
            var valid = File.ReadAllText(store.FilePath); p.Rules[0].Text = "/p invalid";
            Reject(() => store.Save([p])); Check(File.ReadAllText(store.FilePath) == valid);
            Reject(() => store.Save([PresetFactory.BuiltIns()[0]]));
        }));
        test("Presets: corrupt stored data is preserved, rather than replaced by empty defaults", () => InDirectory(directory =>
        {
            var store = new PresetStore(directory); File.WriteAllText(store.FilePath, "{broken");
            Reject(() => store.Load()); Check(File.ReadAllText(store.FilePath) == "{broken");
            File.WriteAllText(store.FilePath, "{\"Version\":1}"); Reject(() => store.Load());
        }));
        test("Presets: unique exports and read-only BOM imports do not overwrite source or earlier exports", () => InDirectory(directory =>
        {
            var store = new PresetStore(directory); var p = Sample();
            var a = store.ExportFile(p); var b = store.ExportFile(p);
            Check(a != b && File.Exists(a) && File.Exists(b));
            var source = Path.Combine(directory, "import.json"); var json = PresetCodec.Export(p);
            File.WriteAllText(source, json, new UTF8Encoding(true));
            var imported = store.ImportFile(source); Check(imported.Id != p.Id && File.ReadAllText(source) == json);
        }));
        test("Presets: duplicate saved profile IDs and overlarge collections cannot replace existing data", () => InDirectory(directory =>
        {
            var store = new PresetStore(directory); var p = Sample(); store.Save([p]); var text = File.ReadAllText(store.FilePath);
            Reject(() => store.Save([p, PresetFactory.Copy(p)]));
            Reject(() => store.Save(Enumerable.Range(0, 65).Select(_ => Sample())));
            Check(File.ReadAllText(store.FilePath) == text);
        }));
    }

    private static EncounterPreset Sample() => new()
    {
        Name = "Example", EncounterId = "example", FightName = "Example Extreme", Category = FightCategory.ExtremeTrial,
        TerritoryId = 100, Rules = [new() { Id = "cast", ActionId = 1234, SourceBaseId = 5678 }],
    };
    private static void Reject(Action action)
    {
        try { action(); } catch(InvalidDataException) { return; }
        throw new InvalidOperationException("Invalid preset was accepted.");
    }
    private static void Check(bool value) { if(!value) throw new InvalidOperationException("Preset assertion failed."); }
    private static void InDirectory(Action<string> action)
    {
        var root = Path.Combine(Path.GetTempPath(), "SnappyCallsPresetTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try { action(root); }
        finally { Directory.Delete(root, recursive: true); }
    }
}
