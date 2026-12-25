using System;

namespace RaidHUD;

internal enum Icon { Pin, Item, Place, Kill, Exit, Heart, Bolt, Drop, Caret, Skull, Up, Down }

/// <summary>The HUD's icons as plain geometry, so they need no picture files. Space is -1 to 1, up is positive.</summary>
internal static class Shapes
{
    private const float Span = 1.12f, Rim = 0.13f;

    /// <summary>One pixel of an icon: white inside, a dark rim outside, smooth edges.</summary>
    internal static (float White, float Alpha) Pixel(Icon icon, int px, int py, int size)
    {
        var scale = size / (2 * Span);
        var d = Distance(icon, (px + 0.5f) / scale - Span, (py + 0.5f) / scale - Span);
        return (Math.Clamp(0.5f - d * scale, 0, 1), Math.Clamp(0.5f - (d - Rim) * scale, 0, 1));
    }

    private static float Distance(Icon icon, float x, float y) => icon switch
    {
        Icon.Pin => Cut(Math.Min(Circle(x, y, 0, 0.35f, 0.55f), Poly(x, y, -0.5f, 0.12f, 0.5f, 0.12f, 0, -0.92f)), Circle(x, y, 0, 0.35f, 0.2f)),
        Icon.Item => Cut(Math.Min(Box(x, y, 0, -0.18f, 0.82f, 0.55f), Cut(Box(x, y, 0, 0.5f, 0.38f, 0.3f), Box(x, y, 0, 0.42f, 0.2f, 0.2f))),
            Cut(Box(x, y, 0, 0, 1, 0.06f), Box(x, y, 0, 0, 0.16f, 0.2f))),
        Icon.Place => Math.Min(Math.Min(Box(x, y, 0, 0.5f, 0.19f, 0.42f), Poly(x, y, -0.6f, 0.2f, 0.6f, 0.2f, 0, -0.45f)),
            Box(x, y, 0, -0.78f, 0.8f, 0.14f)),
        Icon.Kill => Math.Min(Math.Min(Math.Abs(Circle(x, y, 0, 0, 0.58f)) - 0.1f, Circle(x, y, 0, 0, 0.16f)),
            Math.Min(Box(Math.Abs(x), y, 0.76f, 0, 0.22f, 0.1f), Box(x, Math.Abs(y), 0, 0.76f, 0.1f, 0.22f))),
        Icon.Exit => Math.Min(Cut(Box(x, y, 0.46f, 0, 0.46f, 0.9f), Box(x, y, 0.2f, 0, 0.52f, 0.68f)),
            Math.Min(Box(x, y, -0.55f, 0, 0.4f, 0.17f), Poly(x, y, -0.25f, 0.5f, -0.25f, -0.5f, 0.42f, 0))),
        Icon.Heart => Math.Min(Circle(Math.Abs(x), y, 0.42f, 0.3f, 0.46f), Poly(x, y, -0.82f, 0.08f, 0, 0.42f, 0.82f, 0.08f, 0, -0.85f)),
        Icon.Bolt => Poly(x, y, 0.2f, 0.95f, -0.62f, -0.12f, -0.08f, -0.12f, -0.22f, -0.95f, 0.62f, 0.2f, 0.08f, 0.2f),
        Icon.Drop => Math.Min(Circle(x, y, 0, -0.3f, 0.56f), Poly(x, y, -0.52f, -0.08f, 0, 0.92f, 0.52f, -0.08f)),
        Icon.Skull => Cut(Cut(Cut(Math.Min(Circle(x, y, 0, 0.22f, 0.7f), Box(x, y, 0, -0.55f, 0.4f, 0.35f)), Circle(Math.Abs(x), y, 0.29f, 0.12f, 0.2f)),
            Poly(x, y, -0.12f, -0.3f, 0.12f, -0.3f, 0, -0.06f)), Box(Math.Abs(x), y, 0.14f, -0.75f, 0.045f, 0.18f)),
        Icon.Up => Math.Min(Poly(x, y, -0.85f, 0.05f, 0, 0.95f, 0.85f, 0.05f), Box(x, y, 0, -0.4f, 0.3f, 0.5f)),
        Icon.Down => Math.Min(Poly(x, y, -0.85f, -0.05f, 0, -0.95f, 0.85f, -0.05f), Box(x, y, 0, 0.4f, 0.3f, 0.5f)),
        _ => Poly(x, y, -0.8f, 0.6f, 0.8f, 0.6f, 0, -0.6f),
    };

    private static float Cut(float a, float b) => Math.Max(a, -b);

    private static float Circle(float x, float y, float cx, float cy, float r) => Len(x - cx, y - cy) - r;

    private static float Box(float x, float y, float cx, float cy, float w, float h)
    {
        float dx = Math.Abs(x - cx) - w, dy = Math.Abs(y - cy) - h;
        return Len(Math.Max(dx, 0), Math.Max(dy, 0)) + Math.Min(Math.Max(dx, dy), 0);
    }

    private static float Poly(float x, float y, params float[] p)
    {
        int n = p.Length / 2;
        float best = float.MaxValue;
        var inside = false;
        for (int i = 0, j = n - 1; i < n; j = i++)
        {
            float ax = p[i * 2], ay = p[i * 2 + 1], bx = p[j * 2], by = p[j * 2 + 1], ex = bx - ax, ey = by - ay;
            var t = Math.Clamp(((x - ax) * ex + (y - ay) * ey) / (ex * ex + ey * ey), 0, 1);
            best = Math.Min(best, Len(x - ax - ex * t, y - ay - ey * t));
            if (ay > y != by > y && x < ex * (y - ay) / ey + ax) inside = !inside;
        }
        return inside ? -best : best;
    }

    private static float Len(float x, float y) => (float)Math.Sqrt(x * x + y * y);
}
