using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using SnappyCalls.UI.Atelier;

namespace SnappyCalls.UI.Atelier.Components;

internal static class Hit
{
    public readonly record struct Result(bool Clicked, bool Hovered, bool Held);
    public static Result Area(string id, Vector2 size, bool enabled = true, bool handCursor = true)
    {
        size = Vector2.Max(size, Vector2.One);
        if (!enabled)
        {
            ImGui.Dummy(size);
            return default;
        }
        bool action = ImGui.InvisibleButton(id, size);
        bool over = ImGui.IsItemHovered();
        if (over && handCursor)
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        return new(action, over, ImGui.IsItemActive());
    }
}
internal static class Tooltip
{
    public static void Show(string message)
    {
        if (!string.IsNullOrWhiteSpace(message))
            ImGui.SetTooltip(message);
    }
}
internal static class IconButton
{
    public static bool Draw(FontAwesomeIcon glyph, string id, float size, Vector4? color = null, string? tooltip = null, bool enabled = true)
    {
        var min = ImGui.GetCursorScreenPos();
        var hit = Hit.Area(id, new Vector2(size), enabled);
        float fade = Motion.Hover(Motion.Key(id), hit.Hovered);
        float press = Motion.Press(Motion.Key(id, 11), hit.Held);
        if (hit.Held || ImGui.IsItemFocused())
            Paint.Surface(ImGui.GetWindowDrawList(), min, min + new Vector2(size), Styling.CardRounding, Styling.WithAlpha(Styling.AccentGlow, .13f), Styling.AccentGlow);
        if (fade > 0f || press > 0f)
            Paint.Glass(ImGui.GetWindowDrawList(), min, min + new Vector2(size), size * .28f, Styling.AccentGlow, .10f, fade);
        TextDraw.IconCentered(glyph, min + new Vector2(size * .5f), Vector4.Lerp(color ?? Styling.TextSecondary, Styling.TextStrong, fade));
        if (hit.Hovered && tooltip != null)
            Tooltip.Show(tooltip);
        return hit.Clicked;
    }
}
internal static class PillButton
{
    public enum Emphasis
    {
        Ghost, Tinted, Filled
    }
    public static bool Draw(string id, string label, Vector4 accent, Emphasis emphasis = Emphasis.Tinted,
        FontAwesomeIcon? icon = null, bool enabled = true, float height = 28f, string? tooltip = null, float width = 0f)
    {
        float s = ImGuiHelpers.GlobalScale;
        float h = height * s;
        string visible = TextDraw.Truncate(label, width > 0 ? width - 26f * s : 600f);
        float w = width > 0 ? width : MathF.Max(56f * s, ImGui.CalcTextSize(visible).X + 31f * s + (icon.HasValue ? 20f * s : 0f));
        var p = ImGui.GetCursorScreenPos();
        var result = Hit.Area(id, new Vector2(w, h), enabled);
        var response = Motion.Hover(Motion.Key(id), result.Hovered);
        float press = Motion.Press(Motion.Key(id, 11), result.Held);
        var dl = ImGui.GetWindowDrawList();
        var fill = emphasis switch
        {
            Emphasis.Filled => Vector4.Lerp(accent, Styling.AccentGlowSoft, response * .18f),
            Emphasis.Tinted => Styling.WithAlpha(accent, .14f + .10f * response),
            _ => Styling.WithAlpha(Styling.Surface2, .20f + .58f * response)
        };
        fill = Styling.Mix(fill, Styling.AccentGlowSoft, Math.Clamp(press, 0, 1) * .12f);
        if (!enabled)
            fill = Styling.WithAlpha(Styling.Surface1, .55f);
        var stroke = Styling.WithAlpha(emphasis == Emphasis.Ghost ? Styling.BorderDim : accent, .42f + .24f * response);
        if (ImGui.IsItemFocused())
            stroke = Styling.AccentGlow;
        if (Themes.Current.Atmosphere == ThemeAtmosphere.Scan)
            Paint.Surface(dl, p, p + new Vector2(w, h), 0, fill, stroke);
        else
            Paint.Pill(dl, p, p + new Vector2(w, h), fill, stroke);
        if (response > .12f && enabled)
            Paint.Glow(dl, p, p + new Vector2(w, h), h * .5f, accent, .33f * response);
        Vector4 ink = enabled ? (emphasis == Emphasis.Filled ? Styling.InkOnGlow : Styling.TextStrong) : Styling.TextMuted;
        float textWidth = ImGui.CalcTextSize(visible).X;
        float cx = p.X + (w - textWidth) * .5f;
        if (icon.HasValue)
        {
            TextDraw.IconCentered(icon.Value, new Vector2(p.X + 17f * s, p.Y + h * .5f), ink);
            cx = p.X + 30f * s;
        }
        TextDraw.At(visible, new Vector2(cx, p.Y + (h - ImGui.GetFontSize()) * .5f), ink);
        if (result.Hovered && tooltip != null)
            Tooltip.Show(tooltip);
        return result.Clicked;
    }
}
internal static class HeroButton
{
    public static bool Draw(FontAwesomeIcon icon, string title, string? sublabel, Vector4 accent, bool enabled, string? disabledReason = null, float width = 0f)
    {
        float s = ImGuiHelpers.GlobalScale;
        float w = width > 0f ? width : ImGui.GetContentRegionAvail().X;
        float h = Layout.HeroButtonHeight * s;
        var p = ImGui.GetCursorScreenPos();
        ImGui.PushID(title);
        var click = Hit.Area("##action", new Vector2(w, h), enabled);
        float hover = Motion.Hover(Motion.Key("##action"), click.Hovered);
        ImGui.PopID();
        var from = p;
        var to = from + new Vector2(w, h);
        var dl = ImGui.GetWindowDrawList();
        var fill = enabled ? Vector4.Lerp(accent, Styling.AccentGlowSoft, hover * .10f) : Styling.Surface1;
        Paint.Gradient(dl, from, to, Styling.Mix(fill, Vector4.One, .09f), fill, 11f * s);
        if (enabled)
            Paint.Glow(dl, from, to, 11f * s, accent, .20f + hover * .35f);
        var ink = enabled ? Styling.InkOnGlow : Styling.TextMuted;
        TextDraw.IconCentered(enabled ? icon : FontAwesomeIcon.Lock, new Vector2(from.X + 23f * s, from.Y + h * .5f), ink);
        TextDraw.At(TextDraw.Truncate(title, MathF.Max(48f, w * .68f - 52f * s)),
          new Vector2(from.X + 44f * s, from.Y + (h - ImGui.GetFontSize()) * .5f), ink);
        string? extra = enabled ? sublabel : disabledReason ?? sublabel;
        if (extra != null && w > 210f * s)
            TextDraw.Right(TextDraw.Truncate(extra, w * .25f), to.X - 16f * s, from.Y + (h - ImGui.GetFontSize()) * .5f, Styling.WithAlpha(ink, .75f));
        return click.Clicked;
    }
}
internal static class PageHeader
{
    public static void Draw(string title, string subtitle, Vector4? subtitleColor = null)
    {
        using (Fonts.PushThemeHeading())
            ImGui.TextUnformatted(title);
        if (!string.IsNullOrEmpty(subtitle))
            ImGui.TextColored(subtitleColor ?? Styling.TextDim, subtitle);
        ImGui.Dummy(new Vector2(1, 10f * ImGuiHelpers.GlobalScale));
    }
}
internal static class StatTile
{
    public static void Draw(string label, string value, string? sub, Vector4 accent, float width, float height = 66f)
    {
        float scale = ImGuiHelpers.GlobalScale;
        var p = ImGui.GetCursorScreenPos();
        var size = new Vector2(width, height * scale);
        var dl = ImGui.GetWindowDrawList();
        Paint.Surface(dl, p, p + size, 10f * scale, Styling.WithAlpha(Styling.Surface1, .78f), Styling.WithAlpha(accent, .28f));
        dl.AddCircleFilled(p + new Vector2(14f, 16f) * scale, 2.5f * scale, Paint.Col(accent));
        TextDraw.At(TextDraw.Truncate(label, width - 28f * scale), p + new Vector2(22f, 9f) * scale, Styling.TextSecondary);
        using (Fonts.PushHeadline())
            TextDraw.At(TextDraw.Truncate(value, width - 26f * scale), p + new Vector2(13f, 31f) * scale, Styling.TextStrong);
        if (sub != null)
            TextDraw.Right(TextDraw.Truncate(sub, width * .62f), p.X + width - 10f * scale, p.Y + size.Y - 23f * scale, Styling.TextDim);
        ImGui.Dummy(size);
    }
}
internal static class ToggleSwitch
{
    public static bool Draw(string id, ref bool value)
    {
        float s = ImGuiHelpers.GlobalScale;
        var p = ImGui.GetCursorScreenPos();
        var box = new Vector2(40f, 22f) * s;
        var hit = Hit.Area(id, box);
        if (hit.Clicked)
            value = !value;
        float fraction = Motion.Approach(Motion.Key(id, 7), value ? 1f : 0f, 20f);
        var dl = ImGui.GetWindowDrawList();
        Paint.Pill(dl, p, p + box, Vector4.Lerp(Styling.Surface2, Styling.AccentGlow, fraction), Styling.BorderDim);
        var knob = new Vector2(p.X + (11f + fraction * 18f) * s, p.Y + box.Y * .5f);
        dl.AddCircleFilled(knob, 8.1f * s, Paint.Col(value ? Styling.InkOnGlow : Styling.TextSecondary));
        return hit.Clicked;
    }
}
