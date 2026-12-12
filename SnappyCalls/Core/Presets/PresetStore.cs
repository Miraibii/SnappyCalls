using System.Text;
using System.Text.Json;

namespace SnappyCalls.Core.Presets;

/// <summary>Persists user profiles atomically and exports unique files. Built-ins are never written here.</summary>
public sealed class PresetStore
{
    private const int MaximumCollectionBytes = 8 * 1024 * 1024;
    private const int MaximumProfiles = 64;

    /// <summary>Creates a file-store descriptor without modifying existing files.</summary>
    /// <param name="configurationDirectory">Plugin-owned configuration directory.</param>
    public PresetStore(string configurationDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(configurationDirectory);
        var directory = System.IO.Path.GetFullPath(configurationDirectory);
        FilePath = System.IO.Path.Combine(directory, "Presets.json");
        ExportsDirectory = System.IO.Path.Combine(directory, "PresetExports");
    }

    /// <summary>User-profile collection path. Existing contents win over defaults.</summary>
    public string FilePath { get; }
    /// <summary>Directory containing create-new exports.</summary>
    public string ExportsDirectory { get; }

    /// <summary>Loads user profiles. A missing file returns an empty list; malformed data is preserved and rejected.</summary>
    /// <returns>Validated detached profiles.</returns>
    /// <exception cref="InvalidDataException">An existing file has invalid schema, encoding or data.</exception>
    public List<EncounterPreset> Load()
    {
        if (!File.Exists(FilePath)) return [];
        try
        {
            var json = ReadBounded(FilePath, MaximumCollectionBytes);
            using var document = PresetCodec.ParseStrict(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("Version", out var version) ||
                version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var schema) || schema != 1 || !document.RootElement.TryGetProperty("Presets", out var entries))
                throw new InvalidDataException("Stored presets must declare Version 1 and a Presets collection.");
            if (entries.ValueKind != JsonValueKind.Array || entries.GetArrayLength() > MaximumProfiles)
                throw new InvalidDataException("Preset collection must contain at most 64 user profiles.");
            foreach (var entry in entries.EnumerateArray())
            {
                PresetCodec.CheckSize(entry.GetRawText(), PresetCodec.MaximumBytes);
                PresetCodec.CheckShape(entry);
            }
            var collection = JsonSerializer.Deserialize<CollectionDocument>(document.RootElement.GetRawText(), PresetCodec.Options)
                ?? throw new InvalidDataException("Preset collection must be an object.");
            if (collection.Version != 1) throw new InvalidDataException("Unsupported preset collection schema.");
            ValidateCollection(collection.Presets);
            return collection.Presets;
        }
        catch (Exception ex) when (ex is JsonException or DecoderFallbackException)
        { throw new InvalidDataException("Stored presets are invalid; the original file was not changed.", ex); }
    }

    /// <summary>Atomically saves a validated user collection and keeps the previous document as Presets.json.bak.</summary>
    /// <param name="presets">At most 64 user profiles with distinct identities.</param>
    /// <exception cref="InvalidDataException">Profiles or the collection violate bounds.</exception>
    public void Save(IEnumerable<EncounterPreset> presets)
    {
        ArgumentNullException.ThrowIfNull(presets);
        var profiles = presets.Take(MaximumProfiles + 1).ToList();
        ValidateCollection(profiles);
        var json = JsonSerializer.Serialize(new CollectionDocument { Presets = profiles }, PresetCodec.Options);
        PresetCodec.CheckSize(json, MaximumCollectionBytes);
        var directory = System.IO.Path.GetDirectoryName(FilePath)!;
        Directory.CreateDirectory(directory);
        var temporary = System.IO.Path.Combine(directory, "presets-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var bytes = Encoding.UTF8.GetBytes(json);
                stream.Write(bytes); stream.Flush(flushToDisk: true);
            }
            if (File.Exists(FilePath)) File.Replace(temporary, FilePath, FilePath + ".bak");
            else File.Move(temporary, FilePath);
        }
        finally
        {
            // Only our uniquely named temporary file may be removed; user data and backups are preserved.
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    /// <summary>Writes a validated profile to a unique export path, without replacing an earlier export.</summary>
    /// <param name="preset">User profile or built-in profile.</param>
    /// <returns>Absolute path of the new JSON file.</returns>
    public string ExportFile(EncounterPreset preset)
    {
        var json = PresetCodec.Export(preset);
        Directory.CreateDirectory(ExportsDirectory);
        var path = System.IO.Path.Combine(ExportsDirectory, $"preset-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.json");
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        stream.Write(Encoding.UTF8.GetBytes(json));
        return path;
    }

    /// <summary>Reads one bounded UTF-8 profile from a user-selected JSON file as a new user identity.</summary>
    /// <param name="path">Existing import file path. Files are read only.</param>
    /// <returns>A new detached user profile, not yet saved.</returns>
    public EncounterPreset ImportFile(string path) => PresetCodec.Import(ReadBounded(path, PresetCodec.MaximumBytes));

    private static void ValidateCollection(List<EncounterPreset>? presets)
    {
        if (presets == null || presets.Count > MaximumProfiles) throw new InvalidDataException("Preset collection must contain at most 64 user profiles.");
        var ids = new HashSet<string>();
        foreach (var preset in presets)
        {
            PresetValidator.ValidateOrThrow(preset);
            if (!ids.Add(preset.Id)) throw new InvalidDataException("Duplicate user profile identity: " + preset.Id);
        }
    }

    private static string ReadBounded(string path, int maximum)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > maximum) throw new InvalidDataException("Preset file exceeds its size limit.");
        var bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new InvalidDataException("Preset file changed while being read.");
        var text = new UTF8Encoding(false, true).GetString(bytes);
        return text.StartsWith('\uFEFF') ? text[1..] : text;
    }

    private sealed class CollectionDocument
    {
        public int Version { get; set; } = 1;
        public List<EncounterPreset> Presets { get; set; } = [];
    }
}
