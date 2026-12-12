using System;
using System.Numerics;
using System.Collections.Generic;
using System.IO;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Utility.Raii;

namespace SnappyCalls.UI.Atelier;

// Use Dalamud-managed fonts so text follows the client's glyph and lifetime rules.
internal static class Fonts
{
    private static IFontHandle? body, headline, title;
    // All supported language scripts and FFXIV private-use game glyphs require
    // one consistent font across language changes.
    public static void SetLanguage(string? language)
    { /* same glyph-safe font for every language */
    }
    private static bool ready;
    private sealed class Empty : IDisposable
    {
        public void Dispose()
        {
        }
    }
    private static readonly IDisposable none = new Empty();
    public static void Initialize()
    {
        if (ready)
            return;
        var baseSize = Services.PluginInterface.UiBuilder.DefaultFontSpec.SizePx;
        IFontHandle Register(float factor) => CreateTextFont(baseSize * factor);
        try
        {
            body = Register(1.1f);
            headline = Register(1.25f);
            title = Register(1.60f);
            ready = true;
        }
        catch
        {
            Dispose();
            throw;
        }
    }
    internal static IFontHandle CreateTextFont(float size) => Services.PluginInterface.UiBuilder.FontAtlas.NewDelegateFontHandle(build =>
        build.OnPreBuild(tk =>
        {
            // Game symbols and Font Awesome share private-use code points. Keep UI text
            // separate from UiBuilder.IconFont so pasted FFXIV symbols retain their glyphs.
            var config = new SafeFontConfig { SizePx = size };
            var font = tk.AddGameSymbol(config);
            config.MergeFont = font;
            tk.AddDalamudAssetFont(Dalamud.DalamudAsset.NotoSansCjkMedium, config);
            tk.AttachExtraGlyphsForDalamudLanguage(config);
            tk.Font = font;
        }));
    public static IDisposable PushBody() => body?.Push() ?? none;
    public static IDisposable PushHeadline() => headline?.Push() ?? none;
    public static IDisposable PushThemeHeading() => (Themes.Current.LargeHeadings ? title : headline)?.Push() ?? none;
    public static IDisposable PushTitle() => title?.Push() ?? none;
    public static IDisposable PushIcon() => ImRaii.PushFont(UiBuilder.IconFont);
    public static void Dispose()
    {
        var previousBody = body;
        var previousHeadline = headline;
        var previousTitle = title;
        body = headline = title = null;
        ready = false;
        try
        {
            previousBody?.Dispose();
        }
        finally
        {
            try
            {
                previousHeadline?.Dispose();
            }
            finally { previousTitle?.Dispose(); }
        }
    }
}
internal static class TextDraw
{
    public static Vector2 Measure(string value) => ImGui.CalcTextSize(value);
    public static void At(string value, Vector2 location, Vector4 color)
       => ImGui.GetWindowDrawList().AddText(location, ImGui.GetColorU32(color), value);
    public static void Right(string value, float x, float y, Vector4 color)
       => At(value, new Vector2(x - Measure(value).X, y), color);
    public static string Truncate(string value, float allowed)
    {
        if (allowed <= 0)
            return string.Empty;
        if (Measure(value).X <= allowed)
            return value;
        const string ellipsis = "…";
        int lo = 0, hi = value.Length;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (Measure(value[..mid] + ellipsis).X <= allowed)
                lo = mid;
            else
                hi = mid - 1;
        }
        return value[..lo] + ellipsis;
    }
    public static void SmallCaps(string text, Vector2 position, Vector4 color)
       => At(text.ToUpperInvariant(), position, color);
    public static void IconCentered(FontAwesomeIcon icon, Vector2 middle, Vector4 color)
    {
        using (Fonts.PushIcon())
        {
            string glyph = icon.ToIconString();
            var extent = ImGui.CalcTextSize(glyph);
            At(glyph, middle - extent * .5f, color);
        }
    }
}
