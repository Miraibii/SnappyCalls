using System.Text;
using System.Text.Json;

namespace SnappyCalls.Core;

/// <summary>Reads legacy preferences as inert JSON and preserves existing destination data during the rename.</summary>
internal static class LegacyDataMigration
{
    private const int MaximumBytes = 1024 * 1024;
    private const string LegacyName = "SnazzyReworked";

    /// <summary>Returns the sibling legacy plugin directory; does not create or modify any directory.</summary>
    internal static string LegacyDirectory(string newConfigDirectory) =>
        Path.Combine(ParentDirectory(newConfigDirectory), LegacyName);

    /// <summary>Returns the original recording location. Legacy recordings are never moved or rewritten.</summary>
    internal static string LegacyRecordingsDirectory(string newConfigDirectory) =>
        Path.Combine(LegacyDirectory(newConfigDirectory), "Recordings");

    /// <summary>Returns validated legacy schema-1 JSON only if no new plugin configuration exists.</summary>
    /// <remarks>The legacy $type property is plain data. Callers must deserialize with System.Text.Json, not type-name resolution.</remarks>
    /// <exception cref="InvalidDataException">Legacy JSON is malformed, exceeds one MiB, or has an unsupported schema.</exception>
    internal static string? ReadLegacyConfiguration(string newConfigDirectory)
    {
        var parent = ParentDirectory(newConfigDirectory);
        if (File.Exists(Path.Combine(parent, "SnappyCalls.json"))) return null;
        var source = Path.Combine(parent, LegacyName + ".json");
        if (!File.Exists(source)) return null;
        try
        {
            var bytes = ReadBounded(source);
            var text = new UTF8Encoding(false, true).GetString(bytes);
            if (text.StartsWith('\uFEFF')) text = text[1..];
            using var document = JsonDocument.Parse(text);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("Version", out var version) ||
                version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var value) || value != 1)
                throw new InvalidDataException("Legacy SnazzyReworked configuration has an unsupported schema; preserve it and migrate it explicitly.");
            return text;
        }
        catch (Exception ex) when (ex is JsonException or DecoderFallbackException or EndOfStreamException)
        {
            throw new InvalidDataException("Cannot import legacy SnazzyReworked configuration: invalid JSON or an interrupted write. The original file was not changed.", ex);
        }
    }

    /// <summary>Copies the legacy ID profile only if the destination profile is absent. Returns true only after a new copy.</summary>
    /// <exception cref="InvalidDataException">The profile exceeds one MiB or changes while being read.</exception>
    internal static bool CopyLegacyProfile(string newConfigDirectory)
    {
        var destination = Path.Combine(Path.GetFullPath(newConfigDirectory), "EncounterIds.json");
        if (File.Exists(destination)) return false;
        var source = Path.Combine(LegacyDirectory(newConfigDirectory), "EncounterIds.json");
        if (!File.Exists(source)) return false;
        var bytes = ReadBounded(source);
        Directory.CreateDirectory(newConfigDirectory);
        FileStream destinationStream;
        try
        {
            destinationStream = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        }
        catch (IOException) when (File.Exists(destination))
        {
            // A destination created concurrently wins. Never truncate or replace it.
            return false;
        }
        using (destinationStream) destinationStream.Write(bytes);
        return true;
    }

    private static string ParentDirectory(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        return Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)))
            ?? throw new ArgumentException("A plugin configuration directory must have a parent directory.", nameof(directory));
    }

    private static byte[] ReadBounded(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > MaximumBytes) throw new InvalidDataException("Legacy migration input exceeds the one MiB limit; the original file was not changed.");
        var bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new InvalidDataException("Legacy migration input changed during reading; the original file was not changed.");
        return bytes;
    }
}
