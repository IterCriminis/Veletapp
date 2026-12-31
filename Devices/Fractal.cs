using System;
using System.Collections.Generic;
using System.Linq;

namespace Veletapp.Devices;

/// <summary>Fractal Design's Scape headset, through its receiver or its cable. What it answers comes from the notes of
/// ajuste, Scape Local and fractal-scape-protocol (all MIT). Its colours are kept inside: they are sent once, when
/// chosen, as Fractal's own page does. Nothing here touches its program or its factory settings. Never tried on a real one.</summary>
internal sealed class FractalScape : Peripheral
{
    public const int Vendor = 0x36BC, Receiver = 0x0001, Cable = 0x2001;
    public override string Maker => "Fractal"; public override bool HasBattery => true; public override bool Keeps => true;
    private readonly bool _cable;

    public static bool IsChannel(HidInfo i) => i.Vendor == Vendor && i.Product is Receiver or Cable && i.UsagePage == 0xFF00 && i.Usage == 1 && i.OutLength >= 64;
    private FractalScape(HidPort p, HidInfo i) : base(p) { _cable = i.Product == Cable; Name = "Fractal Scape"; Kind = DeviceKind.Auriculares; Lights = LightKind.Whole; }
    public static FractalScape? Try(HidPort p, HidInfo i, Action<string> say)
    {
        if (i.Vendor != Vendor) return null; var d = new FractalScape(p, i); if (d.State() is not { } s) return null;
        say($"[Fractal] Scape {(d._cable ? "por cable" : "por el receptor")}: {Convert.ToHexString(s, 0, Math.Min(44, s.Length))}"); return d;
    }

    internal static bool Answers(byte[] q, byte[] a) => a.Length > 4 && a[0] == q[0] && a[1] == q[1] && a[2] == q[2];
    private byte[]? Ask(params byte[] what) { var q = what.Prepend((byte)2).ToArray(); return Port.Ask(q, a => Answers(q, a), 1000); }
    /// <summary>The receiver answers for itself even with the headset on its dock, and then the headset doesn't.</summary>
    private byte[]? State() => _cable || Ask(0x11, 0x21) is { } r && r[4] == 1 ? Ask(0xF1, 0x21) is { Length: > 20 } s && s[3] == 0 ? s : null : null;

    internal static (int, bool)? Battery(byte[] s, bool cable) => s[15] is > 0 and <= 100 ? (s[15], cable) : null;
    public override (int Percent, bool Charging)? Battery() => State() is { } s ? Battery(s, _cable) : null;

    /// <summary>Inside, 55 to 100 stands for 10 to 100 %, and it only moves in steps up or down.</summary>
    internal static int Percent(byte[] s) => s[16] == 1 && s[17] > 50 ? Math.Min(100, (s[17] - 50) * 2) : 0;
    internal static int Inside(int pct) => Math.Clamp(50 + (pct + 5) / 10 * 5, 55, 100);
    public override int? Sidetone() => State() is { } s ? Percent(s) : null;
    public override bool SetSidetone(int pct)
    {
        if (pct < 5) return Ask(0xF1, 0x34, 0, 0) is not null;
        if (Ask(0xF1, 0x34, 1, 0) is not { Length: > 5 } a) return false; int move = Inside(pct) - a[5];
        while (move != 0) { int n = Math.Min(50, Math.Abs(move)); if (Ask(0xF1, 0x34, (byte)(move > 0 ? 2 : 3), (byte)n) is null) return false; move -= Math.Sign(move) * n; }
        return true;
    }

    /// <summary>Which of its three equalizers it uses.</summary>
    public override int? Preset() => State() is { } s && s[6] is >= 1 and <= 3 ? s[6] : null;
    public override bool SetPreset(int n) { if (n is < 1 or > 3) return false; Ask(0xA7, 7, (byte)n); return Preset() == n; }

    // ---- lights --------------------------------------------------------------------------------

    private const int Leds = 12, PerSecond = 20;
    /// <summary>A loop of pictures: how many seconds, what its page would call it, and the colour of a light at a given moment, from 0 to 1.</summary>
    private static byte[] Loop(int seconds, byte[] about, Func<double, int, int> colour)
    {
        int n = seconds * PerSecond; var b = new List<byte> { 0xA5, 0x5A, (byte)n, 0xFF, PerSecond, (byte)seconds }; b.AddRange(about); b.AddRange(new byte[42 - about.Length]);
        for (int f = 0; f < n; f++) for (int l = 0; l < Leds; l++) { int c = colour((double)f / n, l); b.Add((byte)(c >> 16)); b.Add((byte)(c >> 8)); b.Add((byte)c); }
        return b.ToArray();
    }

    /// <summary>What is kept inside for a choice.</summary>
    internal static byte[] Effect(string want)
    {
        static byte[] Rgb(int c) => new[] { (byte)(c >> 16), (byte)(c >> 8), (byte)c };
        if (want == "arcoiris") return Loop(6, new byte[] { 64, 0, 50 }.Concat(Enumerable.Range(0, 6).SelectMany(i => Rgb(Hue(i / 6.0)))).Append((byte)100).ToArray(), (t, l) => Hue(t + (double)l / Leds));
        bool breathe = want.StartsWith("respirar"); int c = Lighting.Rgb.TryParse(breathe ? want[8..].Trim() : want, out int v) ? v : 0x30D158;
        return breathe ? Loop(4, new byte[] { 65, 2, 70 }.Concat(Rgb(c)).Concat(Rgb(0)).Append((byte)100).ToArray(), (t, _) => Dim(c, (int)Math.Round(52 - 48 * Math.Cos(t * 2 * Math.PI))))
            : Loop(1, new byte[] { 66, 1, 100 }.Concat(Rgb(c)).Append((byte)100).ToArray(), (_, _) => c);
    }
    internal static int Hue(double h) { h = (h % 1 + 1) % 1 * 6; double F(double n) => Math.Clamp(Math.Abs((h + n) % 6 - 3) - 1, 0, 1); return (int)(F(0) * 255) << 16 | (int)(F(4) * 255) << 8 | (int)(F(2) * 255); }

    /// <summary>The messages that leave an effect in its only place for one, and show it.</summary>
    internal static List<byte[]> Messages(byte[] effect)
    {
        var l = new List<byte[]> { new byte[] { 0xA4, 1, 1, (byte)effect.Sum(b => b), (byte)effect.Length, (byte)(effect.Length >> 8) } };
        for (int at = 0; at < effect.Length; at += 60) { int n = Math.Min(60, effect.Length - at); var m = new byte[63]; m[0] = 0xA4; m[1] = 2; m[2] = (byte)n; Array.Copy(effect, at, m, 3, n); l.Add(m); }
        l.Add(new byte[] { 0xA4, 3 }); l.Add(new byte[] { 0xA4, 4, 1 }); return l;
    }

    public override bool Keep(string want)
    {
        if (want is "" or "#000000") return Ask(0xA4, 4, (byte)(want == "" ? 1 : 0)) is not null;
        foreach (var m in Messages(Effect(want))) if (Ask(m) is not { } a || a[3] != 0) return false;
        return true;
    }
}
