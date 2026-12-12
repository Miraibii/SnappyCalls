using System.Numerics;

namespace SnappyCalls.UI;

internal static class ShellGeometry
{
    internal static (Vector2 UvMin, Vector2 UvMax) CoverUv(Vector2 target, Vector2 source)
    {
        var a = target.X / MathF.Max(1, target.Y);
        var b = source.X / MathF.Max(1, source.Y);
        var crop = a > b ? new Vector2(1, b / a) : new Vector2(a / b, 1);
        return ((Vector2.One - crop) / 2, (Vector2.One + crop) / 2);
    }

    internal static Vector2 KeepHeaderVisible(Vector2 position, Vector2 size, Vector2 work, Vector2 area, float scale)
        => new(Math.Clamp(position.X, work.X - size.X + 120 * scale, work.X + area.X - 120 * scale),
            Math.Clamp(position.Y, work.Y, work.Y + MathF.Max(0, area.Y - 52 * scale)));

    internal static (Vector2 Position, Vector2 Size) Resize(Vector2 p, Vector2 size, Vector2 delta, int edge, Vector2 min, Vector2 max)
    {
        var next = size;
        if (edge == 0) { next.X = Math.Clamp(size.X - delta.X, min.X, max.X); p.X += size.X - next.X; }
        if (edge is 1 or 4) next.X = Math.Clamp(size.X + delta.X, min.X, max.X);
        if (edge == 2) { next.Y = Math.Clamp(size.Y - delta.Y, min.Y, max.Y); p.Y += size.Y - next.Y; }
        if (edge is 3 or 4) next.Y = Math.Clamp(size.Y + delta.Y, min.Y, max.Y);
        return (p, next);
    }
}
