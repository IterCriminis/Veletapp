using System;
using System.Collections.Generic;

namespace Veletapp.Lighting;

/// <summary>Each key lights up when pressed and fades by itself.</summary>
internal sealed class ReactiveFx : IKeyFx
{
    private readonly KeyFxBoard _b; private readonly KeyFxColors _c; private readonly double _life; private readonly double[] _at; private double _now; private readonly object _gate = new();
    public ReactiveFx(KeyFxBoard b, KeyFxColors c, int speedPct) { _b = b; _c = c; _life = 2.2 - speedPct / 100.0 * 1.9; _at = new double[b.Leds.Length]; Array.Fill(_at, -99); }
    public void KeyDown(int id) { int i = Keyboard.KeyMap.Find(id)?.Led ?? -1; if (i >= 0 && i < _at.Length) lock (_gate) _at[i] = _now; }
    public void Render(int[] w, double t)
    {
        lock (_gate)
        {
            _now = t;
            for (int i = 0; i < w.Length; i++)
            {
                if (i >= _b.Leds.Length || !_b.Leds[i].Mapped) { w[i] = 0; continue; }
                double k = Math.Clamp(1 - (t - _at[i]) / _life, 0, 1); k *= k;
                w[i] = _c.Rainbow ? Rgb.Scale(Rgb.Hue(_b.Leds[i].X), 0.04 + 0.96 * k) : _c.Dual ? Rgb.Lerp(_c.C2, _c.C1, k) : Rgb.Scale(_c.C1, 0.03 + 0.97 * k);
            }
        }
    }
    public void Dispose() { }
}

/// <summary>Colours turning around the middle of the board.</summary>
internal sealed class TornadoFx : IKeyFx
{
    private readonly KeyFxBoard _b; private readonly KeyFxColors _c; private readonly double _rate;
    public TornadoFx(KeyFxBoard b, KeyFxColors c, int speedPct) { _b = b; _c = c; _rate = 0.1 + speedPct / 100.0 * 0.9; }
    public void Render(int[] w, double t)
    {
        for (int i = 0; i < w.Length; i++)
        {
            if (i >= _b.Leds.Length || !_b.Leds[i].Mapped) { w[i] = 0; continue; }
            double x = (_b.Leds[i].X - .5) * _b.Aspect, y = _b.Leds[i].Y - .5, p = Math.Atan2(y, x) / (2 * Math.PI) + Math.Sqrt(x * x + y * y) * 0.18 - t * _rate;
            if (_c.Rainbow) { w[i] = Rgb.Hue(p); continue; }
            double k = 0.5 + 0.5 * Math.Cos(p * 4 * Math.PI);
            w[i] = _c.Dual ? Rgb.Lerp(_c.C2, _c.C1, k) : Rgb.Scale(_c.C1, k * k);
        }
    }
    public void Dispose() { }
}

/// <summary>Every key in the colour the person painted it.</summary>
internal sealed class PaintedFx : IKeyFx
{
    private readonly int[] _w;
    public PaintedFx(int slots, IEnumerable<KeyValuePair<int, string>> paint) { _w = new int[slots]; foreach (var (id, c) in paint) if (Keyboard.KeyMap.Find(id) is { Led: >= 0 } k && k.Led < slots && Rgb.TryParse(c, out int rgb)) _w[k.Led] = rgb; }
    public void Render(int[] w, double t) => Array.Copy(_w, w, Math.Min(w.Length, _w.Length));
    public void Dispose() { }
}
