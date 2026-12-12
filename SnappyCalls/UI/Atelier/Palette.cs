using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace SnappyCalls.UI.Atelier;

internal static class Styling
{
    public static Vector4 AccentGlow => Themes.Current.Accent;
    public static Vector4 AccentGlowSoft => Themes.Current.AccentHover;
    public static Vector4 AccentNebula => Themes.Current.Detail;
    public static Vector4 AccentRose => ThemeDefinition.Hex(Themes.Current.Background.X > .5f ? 0xA4233Cu : 0xF78F9Au);
    public static Vector4 AccentBlue => Themes.Current.Detail;
    public static Vector4 AccentMint => ThemeDefinition.Hex(Themes.Current.Background.X > .5f ? 0x24673Du : 0x80DDB4u);
    public static Vector4 InkOnGlow => Themes.Current.AccentInk;
    public static Vector4 WindowBg => Themes.Current.Background;
    public static Vector4 Surface1 => WithAlpha(Themes.Current.Panel, .68f);
    public static Vector4 Surface2 => WithAlpha(Themes.Current.Raised, .80f);
    public static Vector4 Surface3 => Themes.Current.Hover;
    public static Vector4 BorderDim => Themes.Current.Border;
    public static Vector4 TextStrong => Themes.Current.Text;
    public static Vector4 TextSecondary => Themes.Current.Secondary;
    public static Vector4 TextDim => Themes.Current.Muted;
    public static Vector4 TextMuted => Themes.Current.Muted;
    public static float WindowRounding => Themes.Current.Radius;
    public static float CardRounding => Themes.Current.Radius * .8f;
    public static Vector4 WithAlpha(Vector4 color, float alpha) => new(color.X, color.Y, color.Z, Math.Clamp(alpha, 0f, 1f));
    public static Vector4 Mix(Vector4 a, Vector4 b, float t) => Vector4.Lerp(a, b, Math.Clamp(t, 0f, 1f));
    public static IDisposable PushChrome(Vector2 padding)
    {
        float s = ImGuiHelpers.GlobalScale;
        var styles = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, padding * s)
            .Push(ImGuiStyleVar.WindowRounding, WindowRounding * s)
            .Push(ImGuiStyleVar.WindowBorderSize, 0f)
            .Push(ImGuiStyleVar.PopupBorderSize, 1.25f * s)
            .Push(ImGuiStyleVar.PopupRounding, MathF.Max(3, WindowRounding) * s)
            .Push(ImGuiStyleVar.ChildRounding, CardRounding * s)
            .Push(ImGuiStyleVar.FrameRounding, CardRounding * s)
            .Push(ImGuiStyleVar.FramePadding, new Vector2(9f, 6f) * s)
            .Push(ImGuiStyleVar.ItemSpacing, new Vector2(9f, 8f) * s)
            .Push(ImGuiStyleVar.ScrollbarSize, 9f * s)
            .Push(ImGuiStyleVar.ScrollbarRounding, 9f * s);
        var colors = ImRaii.PushColor(ImGuiCol.WindowBg, WindowBg)
            .Push(ImGuiCol.ChildBg, Vector4.Zero)
            .Push(ImGuiCol.PopupBg, Themes.Current.Panel)
            .Push(ImGuiCol.Border, BorderDim)
            .Push(ImGuiCol.FrameBg, Surface1)
            .Push(ImGuiCol.FrameBgHovered, Surface2)
            .Push(ImGuiCol.FrameBgActive, Surface3)
            .Push(ImGuiCol.Header, WithAlpha(AccentGlow, .25f))
            .Push(ImGuiCol.HeaderHovered, WithAlpha(AccentGlow, .32f))
            .Push(ImGuiCol.HeaderActive, WithAlpha(AccentGlow, .40f))
            .Push(ImGuiCol.CheckMark, AccentGlow)
            .Push(ImGuiCol.SliderGrab, AccentGlow)
            .Push(ImGuiCol.SliderGrabActive, AccentGlowSoft)
            .Push(ImGuiCol.Text, TextStrong)
            .Push(ImGuiCol.TextDisabled, TextMuted)
            .Push(ImGuiCol.Button, Surface2)
            .Push(ImGuiCol.ButtonHovered, Surface3)
            .Push(ImGuiCol.ButtonActive, WithAlpha(AccentGlow, .33f))
            .Push(ImGuiCol.ScrollbarBg, WithAlpha(WindowBg, .4f))
            .Push(ImGuiCol.ScrollbarGrab, BorderDim)
            .Push(ImGuiCol.ScrollbarGrabHovered, AccentGlow)
            .Push(ImGuiCol.ScrollbarGrabActive, AccentGlowSoft)
            .Push(ImGuiCol.TableHeaderBg, Surface2)
            .Push(ImGuiCol.TableRowBg, Vector4.Zero)
            .Push(ImGuiCol.TableRowBgAlt, WithAlpha(Surface2, .3f))
            .Push(ImGuiCol.Separator, WithAlpha(BorderDim, .4f))
            .Push(ImGuiCol.ResizeGrip, Vector4.Zero)
            .Push(ImGuiCol.ResizeGripHovered, Vector4.Zero)
            .Push(ImGuiCol.ResizeGripActive, Vector4.Zero);
        return new ThemeScope(styles, colors);
    }
    private sealed class ThemeScope(IDisposable styles, IDisposable colors) : IDisposable
    {
        public void Dispose() { colors.Dispose(); styles.Dispose(); }
    }
}
internal static class Layout
{
    public const float HeaderHeight = 52f, RailWidth = 64f, RailButton = 42f, DockHeight = 0f;
    public const float ContentPadding = 24f, ContentRightInset = 6f, HeroButtonHeight = 54f;
}
