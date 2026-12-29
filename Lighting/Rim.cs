using System;

namespace Veletapp.Lighting;

/// <summary>An effect that can also say what is on the screen, for the lamps around it.</summary>
internal interface IPicture { /* Rim.W x Rim.H colours */ int[]? Picture { get; } }

/// <summary>The picture as a few colours, and the way round its edge. A place on the edge is a number
/// from 0 to 1: clockwise from the top left corner, looking at the screen.</summary>
internal static class Rim
{
    public const int W = 16, H = 9;
    /// <summary>Width by height of the screen.</summary>
    public static double Ratio = 16.0 / 9;

    public static double TopRight => Ratio / (2 * Ratio + 2);
    public static double BottomRight => 0.5;
    public static double BottomLeft => 0.5 + TopRight;
    public static double Wrap(double t) { t -= Math.Floor(t); return t >= 1 ? 0 : t; }

    /// <summary>Where a place is, from 0 to 1 across and down.</summary>
    public static (double X, double Y) At(double t)
    {
        t = Wrap(t); double a = TopRight, b = 0.5 - a;
        return t < a ? (t / a, 0) : t < 0.5 ? (1, (t - a) / b) : t < 0.5 + a ? (1 - (t - 0.5) / a, 1) : (0, 1 - (t - 0.5 - a) / b);
    }

    /// <summary>The place on the edge nearest to a point.</summary>
    public static double Nearest(double x, double y)
    {
        double a = TopRight, b = 0.5 - a; double cx = Math.Clamp(x, 0, 1), cy = Math.Clamp(y, 0, 1);
        double top = Far(cx, 0), right = Far(1, cy), bottom = Far(cx, 1), left = Far(0, cy), least = Math.Min(Math.Min(top, bottom), Math.Min(left, right));
        return Wrap(least == top ? cx * a : least == right ? a + cy * b : least == bottom ? 0.5 + (1 - cx) * a : 0.5 + a + (1 - cy) * b);
        double Far(double px, double py) { double dx = (x - px) * Ratio, dy = y - py; return dx * dx + dy * dy; }
    }

    /// <summary>How much of the edge a strip covers; meeting where it began is all of it.</summary>
    public static double Length(double from, double to, bool reverse) { double l = Wrap(reverse ? from - to : to - from); return l < 0.005 ? 1 : l; }

    /// <summary>The colours of a strip, from its beginning to its end.</summary>
    public static int[] Strip(int[] grid, double from, double to, bool reverse, int parts)
    {
        parts = Math.Clamp(parts, 1, 255); double l = Length(from, to, reverse); var c = new int[parts];
        for (int i = 0; i < parts; i++)
        {
            int n = Math.Max(3, (int)(l * 60 / parts)); double r = 0, g = 0, b = 0, all = 0;
            for (int k = 0; k < n; k++)
            {
                double t = (i + (k + 0.5) / n) / parts * l; var (x, y) = At(reverse ? from - t : from + t);
                int cx = Math.Clamp((int)(x * W), 0, W - 1), cy = Math.Clamp((int)(y * H), 0, H - 1);
                Take(cx, cy, 1); Take(Math.Clamp(cx + (x <= 0 ? 1 : x >= 1 ? -1 : 0), 0, W - 1), Math.Clamp(cy + (y <= 0 ? 1 : y >= 1 ? -1 : 0), 0, H - 1), 0.5);
            }
            c[i] = Rgb.Pack(r / all, g / all, b / all);
            void Take(int px, int py, double w) { int v = grid[py * W + px]; r += w * (v >> 16 & 255); g += w * (v >> 8 & 255); b += w * (v & 255); all += w; }
        }
        return c;
    }

    /// <summary>The average of a rectangle of cells.</summary>
    public static int Area(int[] grid, int x0, int x1, int y0, int y1)
    {
        double r = 0, g = 0, b = 0; int n = 0;
        for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) { int v = grid[y * W + x]; r += v >> 16 & 255; g += v >> 8 & 255; b += v & 255; n++; }
        return n == 0 ? 0 : Rgb.Pack(r / n, g / n, b / n);
    }

    /// <summary>For effects without a picture: their colours from left to right, the same at every height.</summary>
    public static int[] FromBands(int[] band) { var g = new int[W * H]; for (int i = 0; i < g.Length; i++) g[i] = band[(i % W) * band.Length / W]; return g; }
    public static int[] Dim(int[] grid, int percent) { if (percent >= 100) return grid; var o = new int[grid.Length]; for (int i = 0; i < o.Length; i++) o[i] = Rgb.Scale(grid[i], Math.Clamp(percent, 0, 100) / 100.0); return o; }
}
