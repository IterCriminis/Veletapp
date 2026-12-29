using System;
using System.Linq;

namespace Veletapp.Lighting;

/// <summary>Where one keycap LED physically is. X/Y are 0..1 over the lit area (all mapped keys),
/// <see cref="Vk"/> is the virtual key that owns it, <see cref="Numpad"/> tells the two Enter keys
/// (and the numpad cluster in general) apart.</summary>
internal readonly record struct KeyFxLed(bool Mapped, double X, double Y, int Vk, bool Numpad);

/// <summary>The board an effect paints on. The array index is the wire slot.</summary>
internal sealed class KeyFxBoard
{
    public KeyFxLed[] Leds { get; }

    /// <summary>Width / height of the lit area: multiply an X difference by this to compare it
    /// with a Y difference (round ripples instead of ellipses).</summary>
    public double Aspect { get; }

    public KeyFxBoard(KeyFxLed[] leds, double aspect) { Leds = leds; Aspect = aspect; }

    /// <summary>Stretches raw key centres so the outermost keys land exactly on 0 and 1. The
    /// on-screen drawing has a wide frame around the keys; without this the top and bottom of the
    /// picture (or of a flame) would never reach a key.</summary>
    public static KeyFxBoard FromCentres(KeyFxLed[] raw)
    {
        var on = raw.Where(l => l.Mapped).ToArray();
        if (on.Length == 0) return new KeyFxBoard(raw, 1);
        double x0 = on.Min(l => l.X), x1 = on.Max(l => l.X), y0 = on.Min(l => l.Y), y1 = on.Max(l => l.Y);
        double w = Math.Max(1e-6, x1 - x0), h = Math.Max(1e-6, y1 - y0);
        var leds = raw.Select(l => l.Mapped ? l with { X = (l.X - x0) / w, Y = (l.Y - y0) / h } : l).ToArray();
        return new KeyFxBoard(leds, w / h);
    }

    public int IndexOf(int vk)
    {
        int pad = -1;
        for (int i = 0; i < Leds.Length; i++)
        {
            if (!Leds[i].Mapped || Leds[i].Vk != vk) continue;
            if (!Leds[i].Numpad) return i;
            pad = i;
        }
        return pad;
    }
}

/// <summary>One host-driven effect. <see cref="Render"/> runs on the frame loop's thread, must not
/// block (slow inputs are sampled on their own thread) and never touches the UI.</summary>
internal interface IKeyFx : IDisposable
{
    /// <summary>Fills <paramref name="wire"/> (0xRRGGBB per slot); <paramref name="t"/> is seconds
    /// since the effect started and never goes backwards.</summary>
    void Render(int[] wire, double t);

    /// <summary>A physical key went down. Called from the UI thread.</summary>
    void KeyDown(int vk) { }
}

/// <summary>The panel's Single / Double / Rainbow choice.</summary>
internal readonly record struct KeyFxColors(bool Rainbow, bool Dual, int C1, int C2);

/// <summary>Small colour helpers on packed 0xRRGGBB ints.</summary>
internal static class Rgb
{
    public static int Pack(double r, double g, double b) => (B(r) << 16) | (B(g) << 8) | B(b);
    private static int B(double v) => double.IsNaN(v) ? 0 : (int)Math.Clamp(v + 0.5, 0, 255);

    public static int Lerp(int a, int b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        double M(int s) { int x = (a >> s) & 255, y = (b >> s) & 255; return x + (y - x) * t; }
        return Pack(M(16), M(8), M(0));
    }

    public static int Scale(int c, double k) => Lerp(0, c, k);

    /// <summary>Same hue at full strength: the pickers' default is a dark #900000, which as the
    /// top of a brightness ramp would leave the whole effect dim (there is a slider for that).</summary>
    public static int Full(int c)
    {
        int m = Math.Max((c >> 16) & 255, Math.Max((c >> 8) & 255, c & 255));
        if (m == 0) return 0;
        double k = 255.0 / m;
        return Pack(((c >> 16) & 255) * k, ((c >> 8) & 255) * k, (c & 255) * k);
    }

    public static int Hue(double turns)
    {
        double h = (turns - Math.Floor(turns)) * 6;
        double C(double n) { double k = (n + h) % 6; return 255 * (1 - Math.Clamp(Math.Min(k, 4 - k), 0, 1)); }
        return Pack(C(5), C(3), C(1));
    }

    public static bool TryParse(string? s, out int rgb)
    {
        rgb = 0;
        s = s?.Trim().TrimStart('#');
        return s is { Length: 6 } && int.TryParse(s, System.Globalization.NumberStyles.HexNumber,
            System.Globalization.CultureInfo.InvariantCulture, out rgb);
    }
}

/// <summary>All keys dark: what an effect is replaced with while the backlight is idle-off, so
/// nothing keeps capturing the screen or the audio for a keyboard nobody sees.</summary>
internal sealed class DarkFx : IKeyFx
{
    public void Render(int[] wire, double t) => Array.Clear(wire);
    public void Dispose() { }
}
