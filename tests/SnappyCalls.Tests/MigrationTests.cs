using System.Text;
using System.Text.Json;
using SnappyCalls.Core;

internal static class MigrationTests
{
    internal static void Run(Action<string, Action> test)
    {
        test("Migration: legacy type metadata stays inert and selected preferences survive", () => WithFolder((parent, directory) =>
        {
            var json = "{\"$type\":\"SnazzyReworked.Configuration, SnazzyReworked\",\"Version\":1,\"AnoMechPartyChat\":true,\"SeparateCallouts\":false}";
            var source = Path.Combine(parent, "SnazzyReworked.json");
            File.WriteAllText(source, json);
            var imported = LegacyDataMigration.ReadLegacyConfiguration(directory);
            Check(imported == json && File.ReadAllText(source) == json);
            using var document = JsonDocument.Parse(imported!);
            Check(document.RootElement.GetProperty("AnoMechPartyChat").GetBoolean());
            Check(!document.RootElement.GetProperty("SeparateCallouts").GetBoolean());
        }));
        test("Migration: existing new configuration wins even when legacy JSON is corrupt", () => WithFolder((parent, directory) =>
        {
            File.WriteAllText(Path.Combine(parent, "SnazzyReworked.json"), "{broken");
            var destination = Path.Combine(parent, "SnappyCalls.json");
            File.WriteAllText(destination, "{\"Version\":1,\"LiveEnabled\":false}");
            Check(LegacyDataMigration.ReadLegacyConfiguration(directory) == null);
            Check(File.ReadAllText(destination).Contains("false"));
        }));
        test("Migration: malformed and unsupported legacy schemas are rejected without writes", () => WithFolder((parent, directory) =>
        {
            foreach (var json in new[] { "{broken", "null", "[]", "{}", "{\"Version\":2}", "{\"Version\":\"1\"}", "{\"Version\":true}" })
            {
                var source = Path.Combine(parent, "SnazzyReworked.json"); File.WriteAllText(source, json);
                Throws<InvalidDataException>(() => LegacyDataMigration.ReadLegacyConfiguration(directory));
                Check(File.ReadAllText(source) == json && !File.Exists(Path.Combine(parent, "SnappyCalls.json")));
            }
        }));
        test("Migration: missing legacy files are a no-op and UTF8 BOM is accepted", () => WithFolder((parent, directory) =>
        {
            Check(LegacyDataMigration.ReadLegacyConfiguration(directory) == null);
            Check(!LegacyDataMigration.CopyLegacyProfile(directory));
            File.WriteAllText(Path.Combine(parent, "SnazzyReworked.json"), "{\"Version\":1}", new UTF8Encoding(true));
            Check(LegacyDataMigration.ReadLegacyConfiguration(directory) == "{\"Version\":1}");
        }));
        test("Migration: oversized files are rejected and original recordings are untouched", () => WithFolder((parent, directory) =>
        {
            var source = Path.Combine(parent, "SnazzyReworked.json"); File.WriteAllText(source, new string('x', 1024 * 1024 + 1));
            Throws<InvalidDataException>(() => LegacyDataMigration.ReadLegacyConfiguration(directory));
            var recordings = LegacyDataMigration.LegacyRecordingsDirectory(directory); Directory.CreateDirectory(recordings);
            var recording = Path.Combine(recordings, "AnoMech-existing.json"); File.WriteAllText(recording, "original");
            Check(recordings == Path.Combine(parent, "SnazzyReworked", "Recordings"));
            Check(File.ReadAllText(recording) == "original" && !Directory.Exists(Path.Combine(directory, "Recordings")));
        }));
        test("Migration: ID profile is copied once and never replaces an existing new profile", () => WithFolder((parent, directory) =>
        {
            var legacy = LegacyDataMigration.LegacyDirectory(directory); Directory.CreateDirectory(legacy);
            var source = Path.Combine(legacy, "EncounterIds.json"); File.WriteAllText(source, "{\"Version\":1}");
            Check(LegacyDataMigration.CopyLegacyProfile(directory));
            var destination = Path.Combine(directory, "EncounterIds.json"); Check(File.ReadAllText(destination) == File.ReadAllText(source));
            File.WriteAllText(destination, "new profile"); Check(!LegacyDataMigration.CopyLegacyProfile(directory));
            Check(File.ReadAllText(destination) == "new profile" && File.ReadAllText(source) == "{\"Version\":1}");
        }));
    }

    private static void WithFolder(Action<string, string> action)
    {
        var parent = Path.Combine(Path.GetTempPath(), "SnappyCallsMigrationTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(parent);
        try { action(parent, Path.Combine(parent, "SnappyCalls")); }
        finally { Directory.Delete(parent, true); }
    }
    private static void Check(bool condition) { if (!condition) throw new InvalidOperationException("Migration assertion failed."); }
    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new InvalidOperationException("Expected " + typeof(T).Name);
    }
}
