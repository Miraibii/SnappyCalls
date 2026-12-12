using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;

namespace SnappyCalls.UI.Atelier;

internal static class Ambient
{
    private static readonly string[] TextureNames = ["AmbientDust", "AmbientLight", "AmbientSmoke", "AmbientSpark", "AmbientEmber", "AmbientStar"];
    private static readonly ISharedImmediateTexture?[] Textures = new ISharedImmediateTexture?[6];
    private static readonly IDalamudTextureWrap?[] FrameTextures = new IDalamudTextureWrap?[6];
    private static bool texturesRequested;
    private static readonly bool[] FrameRequested = new bool[6];
    private static string activeTheme = "";
    private static ISharedImmediateTexture? fantasyScene;
    private static bool fantasyRequested;
    private static long lastDraw;
    private static double elapsed;

    public static void Draw(ImDrawListPtr list, Vector2 upper, Vector2 lower, bool? reducedMotion = null)
    {
        var size = lower - upper;
        if (size.X < 2 || size.Y < 2) return;
        var theme = Themes.Current;
        if (activeTheme != theme.Id)
        {
            activeTheme = theme.Id;
            lastDraw = 0;
            elapsed = 0;
        }
        bool still = reducedMotion ?? Motion.Reduced;
        long now = Environment.TickCount64;
        if (!still && lastDraw != 0 && now - lastDraw < 250)
            elapsed += Math.Clamp((now - lastDraw) / 1000.0, 0, .1);
        lastDraw = now;
        float time = still ? 0 : (float)elapsed;
        if (theme.Atmosphere != ThemeAtmosphere.Embers) PrepareTextures();
        list.PushClipRect(upper, lower, true);
        try
        {
            if (theme.Atmosphere == ThemeAtmosphere.Embers) { DrawFantasyScene(list, upper, lower, time); return; }
            if (theme.Atmosphere == ThemeAtmosphere.Veil)
                list.AddRectFilledMultiColor(upper, lower,
                    Paint.Col(Styling.WithAlpha(theme.Detail, .18f)),
                    Paint.Col(Styling.WithAlpha(theme.Accent, .10f)),
                    Paint.Col(Styling.WithAlpha(theme.Background, 0)),
                    Paint.Col(Styling.WithAlpha(theme.Background, 0)));
            Layers(list, upper, size, theme, time, still);
            switch (theme.Atmosphere)
            {
                case ThemeAtmosphere.Veil:
                case ThemeAtmosphere.Reflection:
                    for (int i = 0; i < 3; i++)
                    {
                        float drift = MathF.Sin(time * .07f + i * 2f) * size.X * .12f;
                        float x = upper.X + size.X * (.12f + .31f * i) + drift;
                        float spread = size.X * .13f;
                        list.AddQuadFilled(new(x - spread, upper.Y), new(x + spread, upper.Y),
                            new(x + spread + size.Y * .2f, lower.Y), new(x - spread + size.Y * .2f, lower.Y),
                            Paint.Col(Styling.WithAlpha(theme.Detail, theme.Atmosphere == ThemeAtmosphere.Reflection ? .045f : .035f)));
                    }
                    break;
                case ThemeAtmosphere.Petals:
                    for (int i = 0; i < 13; i++)
                    {
                        var p = Particle(upper, size, i, time * .017f);
                        float radius = 9 + i % 4 * 4;
                        list.AddCircleFilled(p, radius, Paint.Col(Styling.WithAlpha(theme.Detail, .035f)), 16);
                        list.AddCircle(p, radius + 2, Paint.Col(Styling.WithAlpha(theme.Accent, .05f)), 16);
                    }
                    break;
                case ThemeAtmosphere.Scan:
                    for (int i = 0; i <= 16; i++)
                    {
                        float x = upper.X + size.X * i / 16;
                        float y = upper.Y + size.Y * i / 16;
                        uint grid = Paint.Col(Styling.WithAlpha(theme.Detail, .045f));
                        list.AddLine(new(x, upper.Y), new(x, lower.Y), grid);
                        list.AddLine(new(upper.X, y), new(lower.X, y), grid);
                    }
                    float scan = upper.Y + size.Y * ((time * .055f) % 1);
                    list.AddRectFilled(new(upper.X, scan), new(lower.X, scan + 2), Paint.Col(Styling.WithAlpha(theme.Detail, .13f)));
                    if (!still && time % 9 < .14f)
                        list.AddLine(new(upper.X + 12, scan + 11), new(upper.X + size.X * .16f, scan + 11), Paint.Col(Styling.WithAlpha(theme.Accent, .35f)), 2);
                    break;
                case ThemeAtmosphere.Honeycomb:
                    float radiusHex = Math.Clamp(size.X / 18, 18, 38);
                    for (int row = 0; row < 4; row++)
                        for (int col = 0; col < 7; col++)
                        {
                            var center = new Vector2(lower.X - col * radiusHex * 1.74f - radiusHex,
                                upper.Y + radiusHex * (1.5f * row + .75f * (col % 2)) + 15);
                            float pulse = .035f + .025f * (1 + MathF.Sin(time * .35f - col * .6f - row));
                            for (int side = 0; side < 6; side++)
                            {
                                float a = MathF.PI / 3 * side + MathF.PI / 6;
                                float b = a + MathF.PI / 3;
                                list.AddLine(center + new Vector2(MathF.Cos(a), MathF.Sin(a)) * radiusHex,
                                    center + new Vector2(MathF.Cos(b), MathF.Sin(b)) * radiusHex,
                                    Paint.Col(Styling.WithAlpha(theme.Accent, pulse)));
                            }
                        }
                    for (int i = 0; i < 12; i++)
                        list.AddCircleFilled(Particle(upper, size, i, -time * .006f), i % 3 == 0 ? 1.8f : 1,
                            Paint.Col(Styling.WithAlpha(theme.Accent, .12f)), 8);
                    break;
            }
        }
        finally
        {
            list.PopClipRect();
            Array.Clear(FrameTextures);
            Array.Clear(FrameRequested);
        }
    }

    /// <summary>Clears plugin references on the UI thread. Dalamud owns the shared textures and borrowed wraps.</summary>
    public static void Reset()
    {
        Array.Clear(FrameTextures);
        Array.Clear(FrameRequested);
        Array.Clear(Textures);
        texturesRequested = fantasyRequested = false;
        fantasyScene = null;
        activeTheme = "";
        lastDraw = 0;
        elapsed = 0;
    }

    private static void DrawFantasyScene(ImDrawListPtr list, Vector2 upper, Vector2 lower, float time)
    {
        if (!fantasyRequested)
        {
            fantasyRequested = true;
            try { fantasyScene = Services.Textures.GetFromManifestResource(typeof(Plugin).Assembly, "SnappyCalls.Assets.FantasyScene.png"); }
            catch (Exception ex) { Services.Log.Warning(ex, "SnappyCalls fantasy background unavailable."); }
        }
        var image = fantasyScene?.GetWrapOrDefault();
        if (image is null) return;
        int frame = (int)(time * 10) % 78;
        var cell = new Vector2(frame % 13 * 512, frame / 13 * 288);
        var crop = SnappyCalls.UI.ShellGeometry.CoverUv(lower - upper, new Vector2(512, 288));
        var uv0 = (cell + new Vector2(.5f) + crop.UvMin * new Vector2(511, 287)) / new Vector2(6656, 1728);
        var uv1 = (cell + new Vector2(.5f) + crop.UvMax * new Vector2(511, 287)) / new Vector2(6656, 1728);
        float rounding = Styling.WindowRounding * Dalamud.Interface.Utility.ImGuiHelpers.GlobalScale;
        list.AddImageRounded(image.Handle, upper, lower, uv0, uv1, Paint.Col(Vector4.One), rounding);
        list.AddRectFilled(upper, lower, Paint.Col(new Vector4(.015f, .02f, .025f, .70f)), rounding);
    }

    private static void PrepareTextures()
    {
        if (!texturesRequested)
        {
            texturesRequested = true;
            for (int i = 0; i < Textures.Length; i++)
            {
                try
                {
                    Textures[i] = Services.Textures.GetFromManifestResource(typeof(Plugin).Assembly,
                        $"SnappyCalls.Assets.{TextureNames[i]}.png");
                }
                catch (Exception ex) { Services.Log.Warning(ex, "SnappyCalls ambient texture unavailable: " + TextureNames[i]); }
            }
        }
        // Acquire only sprites that are actually drawn. Borrowed wraps remain frame-local.
    }

    private static void Sprite(ImDrawListPtr list, int texture, Vector2 center, Vector2 size, Vector4 color, float alpha)
    {
        if (alpha <= .001f) return;
        if (!FrameRequested[texture])
        {
            FrameRequested[texture] = true;
            FrameTextures[texture] = Textures[texture]?.GetWrapOrDefault();
        }
        var image = FrameTextures[texture];
        if (image is null) return;
        list.AddImage(image.Handle, center - size * .5f, center + size * .5f,
            Vector2.Zero, Vector2.One, Paint.Col(Styling.WithAlpha(color, alpha)));
    }

    private static void Layers(ImDrawListPtr list, Vector2 origin, Vector2 size, ThemeDefinition theme, float time, bool still)
    {
        bool light = theme.Atmosphere is ThemeAtmosphere.Reflection or ThemeAtmosphere.Petals;
        bool embers = theme.Atmosphere == ThemeAtmosphere.Embers;
        bool hive = theme.Atmosphere == ThemeAtmosphere.Honeycomb;
        bool scan = theme.Atmosphere == ThemeAtmosphere.Scan;
        for (int i = 0; i < 3; i++)
        {
            var center = origin + size * new Vector2(.12f + i * .4f + .05f * MathF.Sin(time * .08f + i), .25f + .25f * (i % 2));
            Sprite(list, embers ? 2 : 1, center, size * new Vector2(.62f, .85f),
                i == 1 ? theme.Detail : theme.Accent, light ? .10f : .14f);
        }
        int count = embers ? 42 : hive ? 36 : light ? 12 : 18;
        for (int i = 0; i < count; i++)
        {
            float depth = .35f + (i % 7) / 10f;
            float cycle = time * (embers ? .035f : .009f) * depth + i * .618034f;
            cycle -= MathF.Floor(cycle);
            float x = (i * .754877f) % 1f;
            x += MathF.Sin(time * (.13f + depth * .09f) + i * 1.7f) * (embers ? .035f : .018f);
            var center = origin + size * new Vector2(x, 1 - cycle);
            float fade = MathF.Sin(cycle * MathF.PI);
            float diameter = (embers ? 5 : 8) + depth * (light ? 32 : 12);
            Sprite(list, embers ? 4 : 0, center, new Vector2(diameter, embers ? diameter * 2 : diameter),
                i % 5 == 0 ? theme.Text : theme.Accent, fade * (light ? .19f : .38f) * depth);
            if (hive && i % 9 == 0)
                Sprite(list, 5, center, new Vector2(22 * depth), theme.Accent, fade * .16f);
        }
        if (!scan) return;
        for (int i = 0; i < 10; i++)
        {
            var a = origin + size * new Vector2((i * .173f) % 1, (i * .317f) % 1);
            var b = a + new Vector2(size.X * .12f, 0);
            var c = b + new Vector2(24, 24);
            var d = c + new Vector2(size.X * .09f, 0);
            uint tint = Paint.Col(Styling.WithAlpha(theme.Detail, .11f));
            list.AddLine(a, b, tint); list.AddLine(b, c, tint); list.AddLine(c, d, tint);
            float phase = (time * (.08f + i * .007f) + i * .13f) % 1;
            var packet = phase < .45f ? Vector2.Lerp(a, b, phase / .45f) :
                phase < .6f ? Vector2.Lerp(b, c, (phase - .45f) / .15f) : Vector2.Lerp(c, d, (phase - .6f) / .4f);
            Sprite(list, 0, packet, new Vector2(10), theme.Detail, .5f);
        }
        if (!still)
        {
            float pulse = MathF.Pow(MathF.Max(0, MathF.Sin(time * .38f)), 24);
            Sprite(list, 3, origin + size * new Vector2(.83f, .18f), size * .3f, theme.Detail, pulse * .045f);
        }
    }

    private static Vector2 Particle(Vector2 origin, Vector2 size, int index, float phase)
    {
        float u = ((index * 37 + 17) % 101) / 101f;
        float v = ((index * 59 + 13) % 103) / 103f + phase;
        v -= MathF.Floor(v);
        return origin + size * new Vector2(u + MathF.Sin(phase * 3 + index) * .015f, v);
    }
}
internal static class Dock
{
    public static void Background(ImDrawListPtr dl, Vector2 origin, Vector2 bottom, float radius)
    {
        Paint.Surface(dl, origin, bottom, 8f, Styling.Surface1, Styling.WithAlpha(Styling.BorderDim, .6f));
        Paint.Hairline(dl, origin, new Vector2(bottom.X, origin.Y));
    }
}
