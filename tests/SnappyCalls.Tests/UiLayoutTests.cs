using System.Numerics;
using SnappyCalls.UI;
using SnappyCalls.UI.Atelier;

internal static class UiLayoutTests
{
    internal static void Run(Action<string, Action> test)
    {
        test("UI: only Midnight remains and all retired saved theme IDs resolve to it", () =>
        {
            Check(Themes.All.Select(t => t.Id).SequenceEqual(new[] { "midnight" }));
            foreach (var id in new string?[] { null, "midnight", "hive", "pure-light", "clean-bean", "witcher", "cyberpunk", "removed-theme" })
                Check(Themes.Resolve(id).Id == "midnight");
            Check(Themes.Current.Id == "midnight");
            foreach (var theme in Themes.All) Check(Contrast(theme.Text, theme.Background) >= 4.5);
        });
        test("UI: left/top resize preserve the opposite edge at both size limits", () =>
        {
            var p = new Vector2(150, 100); var size = new Vector2(1100, 800);
            foreach (var delta in new[] { -5000f, -70, 0, 80, 5000 })
            {
                var left = ShellGeometry.Resize(p, size, new(delta, 0), 0, new(900, 600), new(1920, 1080));
                Check(left.Position.X + left.Size.X == p.X + size.X && left.Size.X is >= 900 and <= 1920);
                Check(left.Position.Y == p.Y && left.Size.Y == size.Y);
                var top = ShellGeometry.Resize(p, size, new(0, delta), 2, new(900, 600), new(1920, 1080));
                Check(top.Position.Y + top.Size.Y == p.Y + size.Y && top.Size.Y is >= 600 and <= 1080);
            }
        });
        test("UI: corner resize is based on the drag origin and stays stable without mouse movement", () =>
        {
            var p = new Vector2(100, 100); var size = new Vector2(1100, 800);
            var expected = ShellGeometry.Resize(p, size, new(30, 40), 4, new(900, 600), new(1920, 1080));
            for (var frame = 0; frame < 60; frame++)
                Check(ShellGeometry.Resize(p, size, new(30, 40), 4, new(900, 600), new(1920, 1080)) == expected);
            Check(expected.Position == p && expected.Size == new Vector2(1130, 840));
        });
        test("UI: dragging cannot move the header completely outside the viewport", () =>
        {
            foreach (var scale in new[] { .75f, 1, 1.5f, 2 })
            {
                var work = new Vector2(100, 50); var area = new Vector2(1920, 1080);
                var size = new Vector2(1100, 800) * scale;
                foreach (var target in new[] { new Vector2(-10000), new Vector2(10000), new Vector2(300, 100) })
                {
                    var p = ShellGeometry.KeepHeaderVisible(target, size, work, area, scale);
                    Check(p.Y >= work.Y && p.Y + 52 * scale <= work.Y + area.Y);
                    Check(p.X + size.X >= work.X + 120 * scale && p.X <= work.X + area.X - 120 * scale);
                }
            }
        });
        test("UI: Epithet background cover crops remain centered and inside the atlas cell", () =>
        {
            foreach (var target in new[] { new Vector2(1600, 400), new Vector2(400, 1600), new Vector2(512, 288) })
            {
                var uv = ShellGeometry.CoverUv(target, new(512, 288));
                Check(uv.UvMin.X >= 0 && uv.UvMin.Y >= 0 && uv.UvMax.X <= 1 && uv.UvMax.Y <= 1);
                Check(Vector2.Distance(uv.UvMin + uv.UvMax, Vector2.One) < .00001f);
                Check(MathF.Abs(uv.UvMax.X - uv.UvMin.X - 1) < .00001f || MathF.Abs(uv.UvMax.Y - uv.UvMin.Y - 1) < .00001f);
            }
        });
    }

    private static double Contrast(Vector4 a, Vector4 b)
    {
        static double Linear(float v) => v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);
        static double L(Vector4 v) => .2126 * Linear(v.X) + .7152 * Linear(v.Y) + .0722 * Linear(v.Z);
        return (Math.Max(L(a), L(b)) + .05) / (Math.Min(L(a), L(b)) + .05);
    }

    private static void Check(bool value) { if (!value) throw new Exception("UI layout assertion failed"); }
}
