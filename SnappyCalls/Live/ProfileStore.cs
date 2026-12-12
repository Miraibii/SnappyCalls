using System.Text.Json;

namespace SnappyCalls.Live;

internal sealed class ProfileStore(string directory)
{
    internal string Path { get; } = System.IO.Path.Combine(directory, "EncounterIds.json");
    internal EncounterIds? Profile { get; private set; }
    internal IReadOnlyList<string> Errors { get; private set; } = [];
    internal bool Ready => Profile != null && Errors.Count == 0;

    internal void Reload()
    {
        Profile = null;
        try
        {
            if (!File.Exists(Path))
            {
                Directory.CreateDirectory(directory);
                // Never overwrite an existing profile, even a malformed one.
                using var stream = new FileStream(Path, FileMode.CreateNew, FileAccess.Write);
                JsonSerializer.Serialize(stream, new EncounterIds(), EncounterIds.JsonOptions);
            }
            Profile = JsonSerializer.Deserialize<EncounterIds>(File.ReadAllText(Path), EncounterIds.JsonOptions);
            Errors = Profile?.Validate() ?? ["Encounter profile must not be null."];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            Errors = ["Cannot load EncounterIds.json: " + ex.Message];
        }
    }
}
