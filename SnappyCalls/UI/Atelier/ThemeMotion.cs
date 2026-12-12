using System;

namespace SnappyCalls.UI.Atelier;

internal static class ThemeMotion
{
    internal static float Time(long milliseconds, bool reduced) => reduced ? 0 : milliseconds % 960000L / 1000f;

    internal static float Reveal(float elapsed, float duration, bool reduced)
    {
        if (reduced) return 1;
        float t = Math.Clamp(elapsed / MathF.Max(1, duration), 0, 1);
        return t * t * (3 - 2 * t);
    }

    internal static (float Position, float Velocity) Spring(float position, float velocity, float target, float delta)
    {
        delta = Math.Clamp(delta, 0, .25f);
        float offset = position - target;
        float frequency = MathF.Sqrt(99);
        float decay = MathF.Exp(-9 * delta);
        float cosine = MathF.Cos(frequency * delta);
        float sine = MathF.Sin(frequency * delta);
        return (target + decay * (offset * cosine + (velocity + 9 * offset) / frequency * sine),
            decay * (velocity * cosine - (9 * velocity + 180 * offset) / frequency * sine));
    }
}
