using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace SnappyCalls.UI.Atelier;

internal static class Paint
{
    public static uint Col(Vector4 c) => ImGui.GetColorU32(c);
    public static void Fill(ImDrawListPtr list, Vector2 start, Vector2 end, Vector4 paint, float radius, ImDrawFlags corners = ImDrawFlags.RoundCornersAll)
       => list.AddRectFilled(start, end, Col(paint), MathF.Min(radius, Themes.Current.Radius * ImGuiHelpers.GlobalScale), corners);
    public static void Surface(ImDrawListPtr list, Vector2 start, Vector2 end, float radius, Vector4 baseColor, Vector4 stroke)
    {
        radius = MathF.Min(radius, Themes.Current.Radius * ImGuiHelpers.GlobalScale);
        if (Themes.Current.Atmosphere is ThemeAtmosphere.Reflection or ThemeAtmosphere.Petals)
            Fill(list, start + new Vector2(0, 3), end + new Vector2(0, 3),
                Styling.WithAlpha(Vector4.Zero, .055f), radius);
        var atmosphere = Themes.Current.Atmosphere;
        if (atmosphere == ThemeAtmosphere.Scan)
        {
            float cut = MathF.Min(12 * ImGuiHelpers.GlobalScale, MathF.Min(end.X - start.X, end.Y - start.Y) * .2f);
            void Outline()
            {
                list.PathLineTo(start + new Vector2(cut, 0));
                list.PathLineTo(new Vector2(end.X, start.Y));
                list.PathLineTo(end - new Vector2(0, cut));
                list.PathLineTo(end - new Vector2(cut, 0));
                list.PathLineTo(new Vector2(start.X, end.Y));
                list.PathLineTo(start + new Vector2(0, cut));
            }
            Outline(); list.PathFillConvex(Col(baseColor));
            Outline(); list.PathStroke(Col(stroke), ImDrawFlags.Closed, 1);
            list.AddLine(start + new Vector2(cut, 0), start + new Vector2(MathF.Min(70, end.X - start.X), 0), Col(Styling.AccentGlow), 2);
            list.AddLine(end - new Vector2(cut, 0), end - new Vector2(cut + MathF.Min(24, MathF.Max(0, end.X - start.X - cut * 2)), 0), Col(Styling.WithAlpha(Styling.AccentGlow, .7f)), 2);
            return;
        }
        Fill(list, start, end, baseColor, radius);
        list.AddRect(start, end, Col(stroke), radius, ImDrawFlags.RoundCornersAll, 1f);
        if (atmosphere == ThemeAtmosphere.Embers && end.Y - start.Y > 60)
        {
            list.AddRect(start + new Vector2(3), end - new Vector2(3),
                Col(Styling.WithAlpha(Themes.Current.Accent, .09f)), 1f);
        }

    }
    public static void Pill(ImDrawListPtr list, Vector2 start, Vector2 end, Vector4 baseColor, Vector4 stroke)
       => Surface(list, start, end, MathF.Max(0f, (end.Y - start.Y) * .5f), baseColor, stroke);
    public static void Hairline(ImDrawListPtr list, Vector2 start, Vector2 end)
       => list.AddLine(start, end, Col(Styling.WithAlpha(Styling.BorderDim, .35f)), 1f);
    public static void Glow(ImDrawListPtr list, Vector2 start, Vector2 end, float radius, Vector4 tint, float magnitude)
    {
        for (int layer = 3; layer >= 1; layer--)
        {
            float inflation = layer * 2.3f * ImGuiHelpers.GlobalScale;
            var alpha = Math.Clamp(magnitude, 0f, 1f) * .038f * (4 - layer);
            list.AddRect(start - new Vector2(inflation), end + new Vector2(inflation),
                Col(Styling.WithAlpha(tint, alpha)), radius + inflation, ImDrawFlags.RoundCornersAll, 2f);
        }
    }
    public static void Gradient(ImDrawListPtr list, Vector2 start, Vector2 end, Vector4 a, Vector4 b, float radius)
    {
        radius = MathF.Min(radius, Themes.Current.Radius * ImGuiHelpers.GlobalScale);
        // Use triangle bands to keep the gradient inside rounded corners.
        Fill(list, start, end, b, radius);
        list.PushClipRect(start, end, true);
        float height = MathF.Max(1f, end.Y - start.Y);
        const int slices = 14;
        for (int i = 0; i < slices; i++)
        {
            float top = i / (float)slices;
            var c = Vector4.Lerp(a, b, top);
            c.W *= .45f * (1f - top);
            var min = new Vector2(start.X, start.Y + height * top);
            var max = new Vector2(end.X, start.Y + height * (i + 1) / (float)slices + .5f);
            list.AddRectFilled(min, max, Col(c));
        }
        list.PopClipRect();
        list.AddRect(start, end, Col(Styling.WithAlpha(a, .3f)), radius);
    }
    public static void Glass(ImDrawListPtr list, Vector2 start, Vector2 end, float radius, Vector4 accent, float tint, float hover = 0f, bool elevated = false)
    {
        radius = MathF.Min(radius, Themes.Current.Radius * ImGuiHelpers.GlobalScale);
        var backdrop = Vector4.Lerp(Styling.Surface1, accent, Math.Clamp(tint + hover * .1f, 0f, .42f));
        Fill(list, start, end, Styling.WithAlpha(backdrop, .85f), radius);
        if (hover > .02f) Glow(list, start, end, radius, accent, hover * .65f);
        list.AddRect(start, end, Col(Styling.WithAlpha(accent, .22f + .28f * hover)), radius);
    }
}
