using System;

namespace Veletapp.Lighting;

/// <summary>One colour, still or breathing. Double breathes between both colours; Rainbow spreads
/// the hues along the board (still) or walks through them (breathing).</summary>
internal sealed class SolidFx : IKeyFx
{
    private readonly KeyFxBoard _b; private readonly KeyFxColors _c; private readonly double _rate; private readonly bool _breathe;
    public SolidFx(KeyFxBoard b, KeyFxColors c, int speedPct, bool breathe)
    { _b = b; _c = c; _breathe = breathe; _rate = 0.08 + speedPct / 100.0 * 0.6; }

    public void Render(int[] wire, double t)
    {
        double k = _breathe ? 0.5 - 0.5 * Math.Cos(t * _rate * 2 * Math.PI) : 1;
        for (int i = 0; i < wire.Length; i++)
        {
            if (i >= _b.Leds.Length || !_b.Leds[i].Mapped) { wire[i] = 0; continue; }
            wire[i] = _c.Rainbow ? Rgb.Scale(Rgb.Hue(_breathe ? Math.Floor(t * _rate) * 0.17 : _b.Leds[i].X * 0.85), 0.05 + 0.95 * k)
                    : _c.Dual    ? (_breathe ? Rgb.Lerp(_c.C2, _c.C1, k) : Rgb.Lerp(_c.C1, _c.C2, _b.Leds[i].X))
                    :              Rgb.Scale(_c.C1, 0.04 + 0.96 * k);
        }
    }
    public void Dispose() { }
}

/// <summary>A diagonal wave crossing the board.</summary>
internal sealed class WaveFx : IKeyFx
{
    private readonly KeyFxBoard _b; private readonly KeyFxColors _c; private readonly double _rate;
    public WaveFx(KeyFxBoard b, KeyFxColors c, int speedPct) { _b = b; _c = c; _rate = 0.08 + speedPct / 100.0 * 0.9; }

    public void Render(int[] wire, double t)
    {
        for (int i = 0; i < wire.Length; i++)
        {
            if (i >= _b.Leds.Length || !_b.Leds[i].Mapped) { wire[i] = 0; continue; }
            double p = _b.Leds[i].X * 0.9 + _b.Leds[i].Y * 0.25 - t * _rate;
            if (_c.Rainbow) { wire[i] = Rgb.Hue(p); continue; }
            double k = 0.5 + 0.5 * Math.Cos(p * 2 * Math.PI);
            wire[i] = _c.Dual ? Rgb.Lerp(_c.C2, _c.C1, k) : Rgb.Scale(_c.C1, k * k);
        }
    }
    public void Dispose() { }
}
