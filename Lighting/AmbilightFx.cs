using System;
using System.Linq;

namespace Veletapp.Lighting;

/// <summary>A shrunken picture of the screen: BGRA, top row first, no padding. Never written to
/// after it is published, so readers need no lock.</summary>
internal sealed record ScreenFrame(byte[] Bgra, int Width, int Height, string? Process);

internal interface IScreenSource : IDisposable
{
    /// <summary>Newest frame, or null before the first one.</summary>
    ScreenFrame? Latest { get; }
}

/// <summary>Every key takes the colour of the part of the screen above it, as if the keyboard were
/// a very coarse second monitor.</summary>
internal sealed class AmbilightFx : IKeyFx, IPicture
{
    private readonly KeyFxBoard _b; private readonly AmbilightConfig _cfg; private readonly IScreenSource _src;
    private readonly double _tau;                      // smoothing time constant, seconds
    private readonly double[] _now, _goal;             // r,g,b per slot, linear light 0..1
    private readonly bool[] _fixed; private readonly int[] _fixedRgb;
    private readonly double[] _cells = new double[Rim.W * Rim.H * 3], _cellGoal = new double[Rim.W * Rim.H * 3]; private volatile int[]? _picture;
    /// <summary>The whole screen in a few cells, with the same look as the keys.</summary>
    public int[]? Picture => _picture;
    private ScreenFrame? _seen; private AmbilightGame? _game; private (string? Program, bool On)? _fixedFor; private Mood _mood = Mood.Usual;
    private double _gain = 1, _last; private int _bars, _barsCandidate, _barsSeen;

    // Averages are taken in linear light: averaging the encoded values makes a small bright torch
    // on a black wall vanish, which is precisely the kind of thing an ambilight should show.
    private static readonly double[] Lin = Enumerable.Range(0, 256).Select(i => Math.Pow(i / 255.0, 2.2)).ToArray();

    /// <param name="speedPct">0 = slow, dreamy fades (~0.6 s); 100 = near instant (~0.04 s).</param>
    public AmbilightFx(KeyFxBoard b, AmbilightConfig cfg, int speedPct, IScreenSource src)
    {
        _b = b; _cfg = cfg; _src = src;
        _tau = 0.6 * Math.Pow(1.0 / 15, Math.Clamp(speedPct, 0, 100) / 100.0);
        int n = b.Leds.Length;
        _now = new double[n * 3]; _goal = new double[n * 3]; _fixed = new bool[n]; _fixedRgb = new int[n];
    }

    public void Render(int[] wire, double t)
    {
        double dt = Math.Clamp(t - _last, 0, 0.25); _last = t;
        var f = _src.Latest;
        if (f is not null && !ReferenceEquals(f, _seen)) { _seen = f; Sample(f); }

        var look = _game?.Look ?? _cfg.Default;
        double k = 1 - Math.Exp(-dt / (_tau * _mood.Pace)), enc = 1 / Math.Clamp(look.Gamma, 0.5, 3);

        // Auto gain follows the brightest key slowly, so a dark dungeon is lifted without the
        // whole keyboard pumping on every explosion.
        double peak = 0;
        foreach (double v in _goal) if (v > peak) peak = v;
        double want = peak < 0.002 ? 1 : Math.Clamp(0.8 / peak, 1, Math.Max(1, Math.Min(look.MaxAutoGain, _mood.Lift)));
        _gain += (want - _gain) * (1 - Math.Exp(-dt / (want < _gain ? 0.15 : 1.5)));

        for (int i = 0; i < wire.Length; i++)
        {
            if (i >= _b.Leds.Length || !_b.Leds[i].Mapped) { wire[i] = 0; continue; }
            if (_fixed[i]) { wire[i] = _fixedRgb[i]; continue; }
            int j = i * 3;
            for (int c = 0; c < 3; c++) _now[j + c] += (_goal[j + c] - _now[j + c]) * k;
            wire[i] = Shade(_now, j);
        }
        if (_seen is not null)
        {
            var p = new int[Rim.W * Rim.H];
            for (int i = 0; i < p.Length; i++) { for (int c = 0; c < 3; c++) _cells[3 * i + c] += (_cellGoal[3 * i + c] - _cells[3 * i + c]) * k; p[i] = Shade(_cells, 3 * i); }
            _picture = p;
        }

        int Shade(double[] from, int j)
        {
            double r = from[j] * _gain, g = from[j + 1] * _gain, bl = from[j + 2] * _gain;
            // Averaging many pixels washes colours out (a brown room becomes beige, and beige LEDs
            // look white). Push the tint, not the brightness: pure greys have none and stay grey.
            double hi = Math.Max(r, Math.Max(g, bl)), lo = Math.Min(r, Math.Min(g, bl));
            double s = hi > 1e-6 ? (hi - lo) / hi : 0;
            double push = s > 1e-4 ? (1 - Math.Pow(1 - Math.Min(s, 1), Math.Clamp(look.Saturation, 0, 8))) / s : 1;
            double E(double v) => 255 * Math.Pow(Math.Clamp(hi - (hi - v) * push, 0, 1), enc);
            return Rgb.Pack(E(r), E(g), E(bl));
        }
    }

    private void Sample(ScreenFrame f)
    {
        _game = _cfg.GameFor(f.Process); _mood = _cfg.MoodFor(f.Process);
        if (_fixedFor != (f.Process, _cfg.FixedKeys))
        {
            _fixedFor = (f.Process, _cfg.FixedKeys); Array.Clear(_fixed);
            foreach (var (vk, rgb) in _cfg.FixedFor(f.Process))
                if (_b.IndexOf(vk) is >= 0 and int i) { _fixed[i] = true; _fixedRgb[i] = rgb; }
        }
        var look = _game?.Look ?? _cfg.Default;

        int w = f.Width, h = f.Height;
        if (w <= 0 || h <= 0 || f.Bgra.Length < w * h * 4) return;
        TrackBlackBars(f);
        double C(double v) => Math.Clamp(v, 0, 0.45);
        double x0 = C(look.CropLeft) * w, x1 = w - C(look.CropRight) * w;
        double y0 = _bars + C(look.CropTop) * (h - 2 * _bars), y1 = h - _bars - C(Math.Max(look.CropBottom, _mood.Bottom)) * (h - 2 * _bars);

        double hw = (x1 - x0) * 0.045, hh = (y1 - y0) * 0.11;       // half a key's share of the picture
        for (int i = 0; i < _b.Leds.Length; i++)
        {
            if (!_b.Leds[i].Mapped) continue;
            // Keep the whole box inside the picture so edge keys average as many pixels as the rest.
            double cx = x0 + hw + _b.Leds[i].X * (x1 - x0 - 2 * hw), cy = y0 + hh + _b.Leds[i].Y * (y1 - y0 - 2 * hh);
            int xa = Math.Clamp((int)(cx - hw), 0, w - 1), xb = Math.Clamp((int)Math.Ceiling(cx + hw), xa + 1, w);
            int ya = Math.Clamp((int)(cy - hh), 0, h - 1), yb = Math.Clamp((int)Math.Ceiling(cy + hh), ya + 1, h);
            double r = 0, g = 0, b = 0;
            for (int y = ya; y < yb; y++)
                for (int p = (y * w + xa) * 4, e = (y * w + xb) * 4; p < e; p += 4)
                { b += Lin[f.Bgra[p]]; g += Lin[f.Bgra[p + 1]]; r += Lin[f.Bgra[p + 2]]; }
            double n = (xb - xa) * (yb - ya);
            _goal[i * 3] = r / n; _goal[i * 3 + 1] = g / n; _goal[i * 3 + 2] = b / n;
        }

        for (int cy = 0; cy < Rim.H; cy++)
            for (int cx = 0; cx < Rim.W; cx++)
            {
                int xa = Math.Clamp((int)(x0 + (x1 - x0) * cx / Rim.W), 0, w - 1), xb = Math.Clamp((int)(x0 + (x1 - x0) * (cx + 1) / Rim.W), xa + 1, w), ya = Math.Clamp((int)(y0 + (y1 - y0) * cy / Rim.H), 0, h - 1), yb = Math.Clamp((int)(y0 + (y1 - y0) * (cy + 1) / Rim.H), ya + 1, h);
                double r = 0, g = 0, b = 0;
                for (int y = ya; y < yb; y++) for (int p = (y * w + xa) * 4, e = (y * w + xb) * 4; p < e; p += 4) { b += Lin[f.Bgra[p]]; g += Lin[f.Bgra[p + 1]]; r += Lin[f.Bgra[p + 2]]; }
                double n = (xb - xa) * (yb - ya); int i = 3 * (cy * Rim.W + cx); _cellGoal[i] = r / n; _cellGoal[i + 1] = g / n; _cellGoal[i + 2] = b / n;
            }
    }

    /// <summary>Cinema bars: equal black strips top and bottom are skipped once they have been the
    /// same for 20 frames, so a fade to black doesn't count.</summary>
    private void TrackBlackBars(ScreenFrame f)
    {
        int max = f.Height / 5;
        bool Black(int y)
        {
            for (int p = y * f.Width * 4, e = p + f.Width * 4; p < e; p += 4)
                if (f.Bgra[p] > 12 || f.Bgra[p + 1] > 12 || f.Bgra[p + 2] > 12) return false;
            return true;
        }
        int n = 0;
        while (n <= max && Black(n) && Black(f.Height - 1 - n)) n++;
        if (n > max) return;                                        // whole picture is dark: no evidence
        if (n == _barsCandidate) _barsSeen++; else { _barsCandidate = n; _barsSeen = 0; }
        if (n < _bars || _barsSeen >= 20) _bars = n;
    }

    public void Dispose() => _src.Dispose();
}
