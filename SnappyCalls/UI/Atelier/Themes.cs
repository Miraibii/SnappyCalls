using System;
using System.Numerics;

namespace SnappyCalls.UI.Atelier;

internal enum ThemeAtmosphere { Veil, Reflection, Petals, Embers, Scan, Honeycomb }

internal sealed record ThemeDefinition(
    string Id, string Name, string Description, Vector4 Background, Vector4 Panel,
    Vector4 Raised, Vector4 Hover, Vector4 Border, Vector4 Text, Vector4 Secondary,
    Vector4 Muted, Vector4 Accent, Vector4 AccentHover, Vector4 AccentInk, Vector4 Detail,
    float Radius, float Response, float RevealMs, ThemeAtmosphere Atmosphere, bool LargeHeadings)
{
    internal static Vector4 Hex(uint rgb) => new((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f, 1f);
}

internal static class Themes
{
    internal static readonly ThemeDefinition[] All =
    [
        Create("midnight", "Midnight", "Deep blue-violet surfaces, lavender accents and a soft purple shimmer.",
            0x100D24, 0x1C1533, 0x292040, 0x382951, 0x514375, 0xF2EFFA, 0xC8BFE0, 0xAAA0C5,
            0x9E8CFF, 0xC4B7FF, 0x170F2D, 0x8C45C6, 8, 14, 180, ThemeAtmosphere.Veil, false),
    ];

    internal static readonly string[] Names = Array.ConvertAll(All, theme => theme.Name);
    internal static ThemeDefinition Current { get; private set; } = All[0];
    internal static ThemeDefinition Resolve(string? id)
    {
        foreach (var theme in All)
            if (theme.Id == id) return theme;
        return All[0];
    }
    internal static void Select(string? id) => Current = Resolve(id);

    private static ThemeDefinition Create(string id, string name, string description,
        uint bg, uint panel, uint raised, uint hover, uint border, uint text, uint secondary, uint muted,
        uint accent, uint accentHover, uint ink, uint detail, float radius, float response, float reveal,
        ThemeAtmosphere atmosphere, bool large) => new(id, name, description,
            ThemeDefinition.Hex(bg), ThemeDefinition.Hex(panel), ThemeDefinition.Hex(raised),
            ThemeDefinition.Hex(hover), ThemeDefinition.Hex(border), ThemeDefinition.Hex(text),
            ThemeDefinition.Hex(secondary), ThemeDefinition.Hex(muted), ThemeDefinition.Hex(accent),
            ThemeDefinition.Hex(accentHover), ThemeDefinition.Hex(ink), ThemeDefinition.Hex(detail),
            radius, response, reveal, atmosphere, large);
}
