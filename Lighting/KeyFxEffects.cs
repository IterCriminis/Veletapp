using System;
using System.Collections.Generic;

namespace Veletapp.Lighting;

/// <summary>Flames rising from the space bar row. Stateless noise, so it looks the same at any
/// frame rate. Single: the colour, turning hotter (towards yellow) at the core; Double: second
/// colour at the tips, first at the core.</summary>
internal sealed class FireFx : IKeyFx
{
    private readonly KeyFxBoard _b; private readonly double _speed; private readonly int _tip, _core;

    public FireFx(KeyFxBoard b, KeyFxColors c, int speedPct)
    {
        _b = b; _speed = 0.6 + speedPct / 100.0 * 2.4;
        int c1 = Rgb.Full(c.C1 == 0 ? 0xFF2000 : c.C1);
        _core = c.Dual ? c1 : Rgb.Lerp(c1, 0xFFE000, 0.6);
        _tip  = c.Dual ? Rgb.Full(c.C2) : c1;
    }

    public void Render(int[] wire, double t)
    {
        for (int i = 0; i < wire.Length; i++)
        {
            if (i >= _b.Leds.Length || !_b.Leds[i].Mapped) { wire[i] = 0; continue; }
            var l = _b.Leds[i];
            double up = 1 - l.Y;
            double n = 0.65 * Noise(l.X * 7, l.Y * 2.2 + t * _speed, t * 0.5)
                     + 0.35 * Noise(l.X * 15, l.Y * 4.5 + t * _speed * 1.9, t * 0.9 + 40);
            double heat = Math.Clamp((n - 0.28) * 2.1 + 0.45 - up * 0.85, 0, 1);
            wire[i] = heat < 0.5 ? Rgb.Scale(_tip, heat * 2) : Rgb.Lerp(_tip, _core, heat * 2 - 1);
        }
    }

    /// <summary>3D value noise, 0..1.</summary>
    internal static double Noise(double x, double y, double z)
    {
        int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y), zi = (int)Math.Floor(z);
        double S(double v) => v * v * (3 - 2 * v);
        double fx = S(x - xi), fy = S(y - yi), fz = S(z - zi);
        double L(double a, double b, double k) => a + (b - a) * k;
        double P(int dz) => L(L(H(xi, yi, zi + dz), H(xi + 1, yi, zi + dz), fx),
                              L(H(xi, yi + 1, zi + dz), H(xi + 1, yi + 1, zi + dz), fx), fy);
        return L(P(0), P(1), fz);
    }

    private static double H(int x, int y, int z)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + z * 1440662683);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFFFF) / (double)0xFFFFFF;
        }
    }

    public void Dispose() { }
}

/// <summary>Drops falling down the board, each with a fading tail.</summary>
internal sealed class RainFx : IKeyFx
{
    private struct Drop { public double X, Y, V; public int Color; }

    private readonly KeyFxBoard _b; private readonly KeyFxColors _c; private readonly double _speed;
    private readonly Drop[] _drops; private readonly Random _rnd; private double _last;

    public RainFx(KeyFxBoard b, KeyFxColors c, int speedPct, int? seed = null)
    {
        _b = b; _c = c; _speed = 0.5 + speedPct / 100.0 * 2.0;
        _rnd = seed is int s ? new Random(s) : new Random();
        _drops = new Drop[16];
        for (int i = 0; i < _drops.Length; i++) { Respawn(ref _drops[i]); _drops[i].Y = _rnd.NextDouble() * 2 - 1; }
    }

    private void Respawn(ref Drop d)
    {
        d.X = _rnd.NextDouble(); d.Y = -0.1 - _rnd.NextDouble() * 0.8; d.V = 0.7 + _rnd.NextDouble() * 0.6;
        d.Color = _c.Rainbow ? Rgb.Hue(_rnd.NextDouble())
                : Rgb.Full(_c.Dual && _rnd.Next(2) == 1 ? _c.C2 : _c.C1);
    }

    public void Render(int[] wire, double t)
    {
        double dt = Math.Clamp(t - _last, 0, 0.25); _last = t;
        for (int i = 0; i < _drops.Length; i++)
        {
            _drops[i].Y += _drops[i].V * _speed * dt;
            if (_drops[i].Y > 1.9) Respawn(ref _drops[i]);
        }

        const double Tail = 0.8, HalfWidth = 0.13;
        for (int i = 0; i < wire.Length; i++)
        {
            wire[i] = 0;
            if (i >= _b.Leds.Length || !_b.Leds[i].Mapped) continue;
            var l = _b.Leds[i]; double best = 0; int color = 0;
            foreach (var d in _drops)
            {
                double behind = d.Y - l.Y, dx = Math.Abs(l.X - d.X) * _b.Aspect;
                if (dx > HalfWidth || behind < -0.1 || behind > Tail) continue;
                double k = behind < 0 ? 1 + behind / 0.1 : Math.Pow(1 - behind / Tail, 2);
                if (k > best) { best = k; color = d.Color; }
            }
            wire[i] = Rgb.Scale(color, best);
        }
    }

    public void Dispose() { }
}

/// <summary>A ring that spreads from every key you press. Double paints the second colour as the
/// resting background; Rainbow gives each press its own hue.</summary>
internal sealed class RippleFx : IKeyFx
{
    private readonly KeyFxBoard _b; private readonly KeyFxColors _c; private readonly double _speed;
    private readonly Queue<int> _pending = new();
    private readonly List<(double X, double Y, double T0, int Color)> _rings = new();
    private double _hue;

    private const int MaxRings = 24;

    public RippleFx(KeyFxBoard b, KeyFxColors c, int speedPct)
    { _b = b; _c = c; _speed = 0.8 + speedPct / 100.0 * 3.2; }

    public void KeyDown(int vk) { lock (_pending) if (_pending.Count < MaxRings) _pending.Enqueue(vk); }

    public void Render(int[] wire, double t)
    {
        lock (_pending)
            while (_pending.TryDequeue(out int vk))
            {
                int i = _b.IndexOf(vk);
                if (i < 0) continue;
                _hue += 0.13;
                _rings.Add((_b.Leds[i].X, _b.Leds[i].Y, t, _c.Rainbow ? Rgb.Hue(_hue) : Rgb.Full(_c.C1)));
            }
        double reach = _b.Aspect * 0.75;     // rings die before crossing the whole board
        _rings.RemoveAll(r => (t - r.T0) * _speed > reach);
        if (_rings.Count > MaxRings) _rings.RemoveRange(0, _rings.Count - MaxRings);

        int rest = _c.Dual ? _c.C2 : 0;
        for (int i = 0; i < wire.Length; i++)
        {
            if (i >= _b.Leds.Length || !_b.Leds[i].Mapped) { wire[i] = 0; continue; }
            var l = _b.Leds[i]; double best = 0; int color = 0;
            foreach (var r in _rings)
            {
                double dx = (l.X - r.X) * _b.Aspect, dy = l.Y - r.Y;
                double front = (t - r.T0) * _speed, d = front - Math.Sqrt(dx * dx + dy * dy);
                double k = d < -0.12 ? 0 : d < 0 ? 1 + d / 0.12 : Math.Max(0, 1 - d / 0.45);
                k *= 1 - front / reach;
                if (k > best) { best = k; color = r.Color; }
            }
            wire[i] = Rgb.Lerp(rest, color, best);
        }
    }

    public void Dispose() { }
}

/// <summary>Where <see cref="MusicFx"/> gets its bands (0..1 each, low to high frequency).</summary>
internal interface ISpectrumSource : IDisposable { void Read(float[] bands); }

/// <summary>Spectrum bars: bass on the left, treble on the right, louder = higher.</summary>
internal sealed class MusicFx : IKeyFx
{
    public const int Bands = 20;
    private readonly KeyFxBoard _b; private readonly KeyFxColors _c; private readonly ISpectrumSource _src;
    private readonly float[] _in = new float[Bands]; private readonly double[] _lvl = new double[Bands];
    private readonly double _fall; private double _last;

    public MusicFx(KeyFxBoard b, KeyFxColors c, int speedPct, ISpectrumSource src)
    { _b = b; _c = c; _src = src; _fall = 0.8 + speedPct / 100.0 * 4.2; }

    public void Render(int[] wire, double t)
    {
        double dt = Math.Clamp(t - _last, 0, 0.25); _last = t;
        _src.Read(_in);
        for (int i = 0; i < Bands; i++) _lvl[i] = Math.Max(_in[i], _lvl[i] - _fall * dt);

        for (int i = 0; i < wire.Length; i++)
        {
            if (i >= _b.Leds.Length || !_b.Leds[i].Mapped) { wire[i] = 0; continue; }
            var l = _b.Leds[i];
            double p = l.X * (Bands - 1); int a = (int)p, z = Math.Min(a + 1, Bands - 1);
            double level = _lvl[a] + (_lvl[z] - _lvl[a]) * (p - a);
            double up = 1 - l.Y;
            // One row of keys is 0.2 tall: fade the top of the bar over that instead of snapping.
            double k = Math.Clamp((level * 1.2 - up) / 0.2, 0, 1);
            int c = _c.Rainbow ? Rgb.Hue(l.X * 0.8) : _c.Dual ? Rgb.Lerp(Rgb.Full(_c.C1), Rgb.Full(_c.C2), up) : Rgb.Full(_c.C1);
            wire[i] = Rgb.Scale(c, k);
        }
    }

    public void Dispose() => _src.Dispose();
}

/// <summary>PC load/temperature figures. A temperature is null when no sensor reports it.</summary>
internal readonly record struct PcStats(double Cpu, double Gpu, double Ram, double? CpuTemp, double? GpuTemp);

internal interface IPcStatsSource : IDisposable { PcStats Read(); }

/// <summary>Three gauges on the keys: F1-F12 = CPU load, 1-0 = GPU load, Q-P = RAM. A gauge's
/// colour is the chip's temperature (green to red); RAM, and a chip with no readable temperature,
/// use the load itself. Everything else keeps a faint white so the keys stay legible.</summary>
internal sealed class PcMonitorFx : IKeyFx
{
    private static readonly int[] CpuKeys = { 112, 113, 114, 115, 116, 117, 118, 119, 120, 121, 122, 123 };
    private static readonly int[] GpuKeys = { 49, 50, 51, 52, 53, 54, 55, 56, 57, 48 };
    private static readonly int[] RamKeys = { 81, 87, 69, 82, 84, 89, 85, 73, 79, 80 };

    private readonly KeyFxBoard _b; private readonly IPcStatsSource _src;
    private double _cpu, _gpu, _ram, _last;

    public PcMonitorFx(KeyFxBoard b, IPcStatsSource src) { _b = b; _src = src; }

    public void Render(int[] wire, double t)
    {
        double k = 1 - Math.Exp(-Math.Clamp(t - _last, 0, 1) / 0.35); _last = t;
        var s = _src.Read();
        _cpu += (s.Cpu - _cpu) * k; _gpu += (s.Gpu - _gpu) * k; _ram += (s.Ram - _ram) * k;

        for (int i = 0; i < wire.Length; i++)
            wire[i] = i < _b.Leds.Length && _b.Leds[i].Mapped ? 0x101014 : 0;
        Gauge(wire, CpuKeys, _cpu, s.CpuTemp is double ct ? Heat(ct, 45, 90) : Heat(_cpu, 30, 95));
        Gauge(wire, GpuKeys, _gpu, s.GpuTemp is double gt ? Heat(gt, 45, 85) : Heat(_gpu, 30, 95));
        Gauge(wire, RamKeys, _ram, Heat(_ram, 40, 95));
    }

    /// <summary>Green at <paramref name="cool"/>, through yellow, to red at <paramref name="hot"/>.</summary>
    internal static int Heat(double v, double cool, double hot)
        => Rgb.Hue((1 - Math.Clamp((v - cool) / (hot - cool), 0, 1)) / 3.0);

    private void Gauge(int[] wire, int[] keys, double pct, int color)
    {
        for (int k = 0; k < keys.Length; k++)
        {
            int i = _b.IndexOf(keys[k]);
            if (i < 0 || i >= wire.Length) continue;
            double fill = Math.Clamp(pct / 100 * keys.Length - k, 0, 1);
            wire[i] = Rgb.Lerp(Rgb.Scale(color, 0.10), color, fill);
        }
    }

    public void Dispose() => _src.Dispose();
}
