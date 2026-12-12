using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SnappyCalls.Core.Presets;

/// <summary>Strict, bounded, data-only profile interchange. No type resolution, scripts or commands are evaluated.</summary>
public static class PresetCodec
{
    /// <summary>Maximum UTF-8 bytes for one imported or exported profile.</summary>
    public const int MaximumBytes = 1024 * 1024;

    internal static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        MaxDepth = 16,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    /// <summary>Exports a validated profile with readable string enums. Does not write files.</summary>
    /// <param name="preset">Trusted built-in or user profile.</param>
    /// <returns>Schema-1 JSON.</returns>
    /// <exception cref="InvalidDataException">The profile is invalid or too large.</exception>
    public static string Export(EncounterPreset preset)
    {
        PresetValidator.ValidateOrThrow(preset, true);
        var json = JsonSerializer.Serialize(preset, Options);
        CheckSize(json, MaximumBytes);
        return json;
    }

    /// <summary>Imports a profile as a new user copy. Its supplied identity never overwrites an existing or built-in profile.</summary>
    /// <param name="json">Bounded schema-1 JSON.</param>
    /// <returns>A validated detached profile with a newly generated user identity.</returns>
    /// <exception cref="InvalidDataException">The document violates JSON, schema or data limits.</exception>
    public static EncounterPreset Import(string json)
    {
        var result = Deserialize(json, true);
        result.Id = PresetFactory.NewUserId();
        PresetValidator.ValidateOrThrow(result);
        return result;
    }

    /// <summary>Deserializes and validates a profile while retaining its identity, for local persistence or detached copies.</summary>
    /// <param name="json">Bounded schema-1 JSON.</param>
    /// <param name="allowBuiltIn">True only for trusted application origins or import-before-identity-replacement.</param>
    /// <returns>A detached validated profile.</returns>
    /// <exception cref="InvalidDataException">The document is malformed, ambiguous or invalid.</exception>
    public static EncounterPreset Deserialize(string json, bool allowBuiltIn = false)
    {
        CheckSize(json, MaximumBytes);
        try
        {
            using var document = ParseStrict(json);
            CheckShape(document.RootElement);
            var result = JsonSerializer.Deserialize<EncounterPreset>(document.RootElement.GetRawText(), Options)
                ?? throw new InvalidDataException("Preset must be a JSON object.");
            PresetValidator.ValidateOrThrow(result, allowBuiltIn);
            return result;
        }
        catch (JsonException ex) { throw new InvalidDataException("Preset JSON is invalid or contains unsupported properties or values.", ex); }
    }

    internal static JsonDocument ParseStrict(string json)
    {
        var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
        try { CheckProperties(document.RootElement); return document; }
        catch { document.Dispose(); throw; }
    }

    internal static void CheckShape(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("Version", out var version) ||
            version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var schema) || schema != 1)
            throw new InvalidDataException("Preset must declare Version 1.");
        foreach (var name in new[] { "Name", "EncounterId", "FightName", "Category", "TerritoryId", "Phases", "Rules" })
            if (!root.TryGetProperty(name, out _)) throw new InvalidDataException("Preset must declare " + name + ".");
        if (root.GetProperty("Phases").ValueKind != JsonValueKind.Array || root.GetProperty("Phases").GetArrayLength() is 0 or > 32)
            throw new InvalidDataException("Phases must contain 1..32 entries.");
        if (root.GetProperty("Rules").ValueKind != JsonValueKind.Array || root.GetProperty("Rules").GetArrayLength() > 512)
            throw new InvalidDataException("Rules must contain at most 512 entries.");
    }

    internal static void CheckSize(string? json, int maximum)
    {
        if (string.IsNullOrWhiteSpace(json) || Encoding.UTF8.GetByteCount(json) > maximum)
            throw new InvalidDataException("Preset document is empty or exceeds its UTF-8 size limit.");
    }

    private static void CheckProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new InvalidDataException("Duplicate JSON property: " + property.Name);
                CheckProperties(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var child in element.EnumerateArray()) CheckProperties(child);
    }
}
