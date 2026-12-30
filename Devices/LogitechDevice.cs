using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Veletapp.Devices;

/// <summary>Any Logitech mouse, keyboard or headset that speaks HID++ 2.0, through a receiver, a
/// cable or Bluetooth. A device lists what it can do as numbered features; each is found by number.</summary>
internal sealed partial class LogitechDevice : Peripheral
{
    public const int Vendor = 0x046D;
    private const byte Me = 0x0B;                       // marks our own questions in the answers

    private readonly byte _slot; private readonly HidPort? _long; private readonly Dictionary<int, byte> _features = new(); private int _wait = 600;
    public override string Maker => "Logitech";
    public override bool HasDpi => Has(0x2201) || Has(0x2202);
    public override bool HasRate => Has(0x8060) || Has(0x8061);
    public override bool HasBattery => Has(0x1004) || Has(0x1001) || Has(0x1000) || Has(0x1F20);
    public override int MaxDpi => Has(0x2202) ? 44000 : 25600;

    private LogitechDevice(HidPort p, byte slot, HidPort? big) : base(p) { _slot = slot; _long = big; }

    /// <summary>The channel for long questions: receivers and most devices use one page, wired and Bluetooth ones another.</summary>
    public static bool IsChannel(HidInfo i) => i.Vendor == Vendor && i.OutLength == 20 && (i.UsagePage == 0xFF00 && i.Usage == 2 || i.UsagePage == 0xFF43 && (i.Usage & 0xFF) == 2);
    /// <summary>Where devices may be behind this channel: 0xFF is the device itself.</summary>
    public static byte[] Slots(HidInfo i) => i.Product switch
    {
        0xC52B or 0xC532 or 0xC548 => new byte[] { 1, 2, 3, 4, 5, 6 },                                   // Unifying and Bolt
        >= 0xC517 and <= 0xC54F => new byte[] { 1, 2 },
        _ => new byte[] { 0xFF, 1 },
    };

    /// <summary>Null when nobody answers: asleep, switched off or not there.</summary>
    public static LogitechDevice? Try(HidPort p, HidInfo i, byte slot, HidPort? big, Action<string> log)
    {
        var m = new LogitechDevice(p, slot, big) { _wait = 250 }; if (!m.Ping()) return null; m._wait = 600;
        if (!m.Discover(i)) return null;
        log($"[Logitech] {m.Name} ({m.Kind}, receptor {i.Product:X4}, posición {slot}), funciones: {string.Join(" ", m._features.Keys.Select(k => k.ToString("X4")))}");
        return m;
    }

    private byte[]? Call(byte feature, int function, params byte[] args)
    {
        var r = new byte[20]; r[0] = 0x11; r[1] = _slot; r[2] = feature; r[3] = (byte)(function << 4 | Me); args.CopyTo(r, 4);
        var a = Port.Ask(r, x => x.Length >= 7 && x[1] == _slot && ((x[2] == feature && x[3] == r[3]) || (x[2] is 0xFF or 0x8F && x[3] == feature && x[4] == r[3])), _wait);
        return a is null || a[2] is 0xFF or 0x8F && feature != a[2] ? null : a[4..];
    }

    private byte[]? CallFeature(int id, int function, params byte[] args) => _features.TryGetValue(id, out byte i) ? Call(i, function, args) : null;
    private bool Has(int id) => _features.ContainsKey(id);
    private bool Ping() => Call(0, 1, 0, 0, 0x5A) is { } a && a.Length > 2 && a[2] == 0x5A;

    private bool Discover(HidInfo info)
    {
        foreach (int id in new[] { 0x0003, 0x0005, 0x1004, 0x1001, 0x1000, 0x1F20, 0x2201, 0x2202, 0x8060, 0x8061, 0x8100, 0x8101, 0x8300, 0x8070, 0x8071, 0x8080, 0x8081 })
            if (Call(0, 0, (byte)(id >> 8), (byte)id) is { } a && a[0] != 0) _features[id] = a[0];
        if (_features.Keys.All(k => k == 3)) return false;
        Name = info.Name;
        if (CallFeature(0x0005, 0) is { } n && n[0] is > 0 and < 64)
        {
            var s = new StringBuilder();
            while (s.Length < n[0] && CallFeature(0x0005, 1, (byte)s.Length) is { } part) s.Append(Encoding.ASCII.GetString(part, 0, Math.Min(16, Math.Min(part.Length, n[0] - s.Length))));
            if (s.Length > 0) Name = s.ToString().Trim('\0', ' ');
        }
        if (Name.Length == 0) Name = "Logitech"; int type = CallFeature(0x0005, 2) is { } t ? t[0] : -1;
        if (type == 7) return false;                                                                    // the receiver itself
        Kind = Has(0x8300) || Has(0x1F20) || type == 8 ? DeviceKind.Auriculares : type is 0 or 2 ? DeviceKind.Teclado : type is 3 or 5 || HasDpi ? DeviceKind.Raton : Has(0x8080) || Has(0x8081) ? DeviceKind.Teclado : DeviceKind.Otro;
        Lights = Has(0x8081) || Has(0x8080) && _long is not null ? LightKind.Keys : Has(0x8070) || Has(0x8071) ? LightKind.Whole : LightKind.None;
        return true;
    }

    /// <summary>Every feature number the mouse announces, for the log.</summary>
    public string Everything()
    {
        if (Call(0, 0, 0, 1) is not { } a || a[0] == 0 || Call(a[0], 0) is not { } n) return "";
        var s = new StringBuilder();
        for (int i = 1; i <= Math.Min((int)n[0], 60); i++) if (Call(a[0], 1, (byte)i) is { } f) s.Append((f[0] << 8 | f[1]).ToString("X4")).Append(' ');
        return s.ToString();
    }

    /// <summary>Charge in percent and whether it is charging; null when the mouse doesn't answer.</summary>
    public override (int Percent, bool Charging)? Battery()
    {
        if (CallFeature(0x1004, 1) is { } u)            // charge, coarse level, state
            return (u[0] > 0 ? u[0] : u[1] switch { 8 => 90, 4 => 50, 2 => 20, _ => 5 }, u[2] is 1 or 2 or 3);
        if (CallFeature(0x1001, 0) is { } v) return (FromMillivolts(v[0] << 8 | v[1]), (v[2] & 0x80) != 0);
        if (CallFeature(0x1000, 0) is { } o) return (o[0], o[2] is >= 1 and <= 4);
        if (CallFeature(0x1F20, 0) is { } h && (h[2] & 1) != 0) return (FromMillivolts(h[0] << 8 | h[1]), (h[2] & 2) != 0);
        return null;
    }

    /// <summary>The first number says which program it is, so it has to match what Logitech writes: they
    /// send decimal figures as hexadecimal ones, except where they don't fit.</summary>
    internal static string Plain(int major, int minor, int build)
    {
        string a = major.ToString("X"), b = minor.ToString("X"), c = build.ToString("X"); return (a + b + c).All(char.IsDigit) ? $"{int.Parse(a)}.{int.Parse(b)}.{int.Parse(c)}" : $"{major}.{minor}.{build}";
    }
    public override string? Version()
    {
        if (CallFeature(0x0003, 0) is not { } n) return null;
        for (int i = 0; i < Math.Min((int)n[0], 8); i++)
            if (CallFeature(0x0003, 1, (byte)i) is { } f && f.Length >= 8 && (f[0] & 15) == 0) { Core.Log.Write($"[Firmware] {Name}: {Convert.ToHexString(f, 0, 8)}"); return Plain(f[4], f[5], f[6] << 8 | f[7]); }
        return null;
    }
    /// <summary>The receiver's own, in the older and shorter language it speaks.</summary>
    public static string? ReceiverVersion(HidPort p)
    {
        byte[]? Part(byte which) => p.Ask(new byte[] { 0x10, 0xFF, 0x81, 0xF1, which, 0, 0 }, x => x.Length >= 7 && x[1] == 0xFF && x[2] is 0x81 or 0x8F && x[3] is 0xF1 or 0x81, 500) is { } a && a[2] == 0x81 ? a : null;
        if (Part(1) is not { } v || Part(2) is not { } b) return null; Core.Log.Write($"[Firmware] receptor: {Convert.ToHexString(v)} {Convert.ToHexString(b)}"); return Plain(v[5], v[6], b[5] << 8 | b[6]);
    }

    public override bool Alive() => Ping();
    public override int? Sidetone() => CallFeature(0x8300, 0) is { } a ? a[0] : null;
    public override bool SetSidetone(int pct) => CallFeature(0x8300, 1, (byte)Math.Clamp(pct, 0, 100)) is not null;
    public override int? Sleep() => Kind == DeviceKind.Auriculares && CallFeature(0x1F20, 1) is { } a ? a[0] : null;
    public override bool SetSleep(int minutes) => CallFeature(0x1F20, 2, (byte)Math.Clamp(minutes, 0, 90)) is not null;

    // ---- lights ------------------------------------------------------------------------------

    private bool _ours; private readonly Dictionary<int, int> _shown = new(); private long _all;

    public override bool Paint(Func<int, int?> key, int rest)
    {
        if (!_ours)
        {
            // From here on the PC draws; its own effects would paint over ours.
            TakeControl(true); CallFeature(0x8071, 5, 1, 3, 5); CallFeature(0x8070, 8, 1); _ours = true; _shown.Clear(); _still = null;
            if (Lights == LightKind.Keys) PlainColor(0);
        }
        if (Lights == LightKind.Whole)
        {
            // Each change is a message for every zone, and the radio also carries the movement: only what is seen.
            long t = Environment.TickCount64; if (_shown.TryGetValue(-1, out int now) && (now == rest || t - _all < 200 || t - _all < 1500 && Near(now, rest))) return true;
            _all = t; _shown[-1] = rest; return PlainColor(rest);
        }
        if (Environment.TickCount64 - _all > 5000) { _all = Environment.TickCount64; _shown.Clear(); }
        var change = new List<(int Usage, int Color)>();
        foreach (int u in Usages) { int c = key(u) ?? rest; if (!_shown.TryGetValue(u, out int old) || old != c) change.Add((u, c)); }
        if (change.Count == 0) return true;
        if (Has(0x8081)) return PaintZones(change);
        var r = new byte[64];
        foreach (var part in change.Chunk(14))
        {
            Array.Clear(r); r[0] = 0x12; r[1] = _slot; r[2] = _features[0x8080]; r[3] = 3 << 4 | Me; r[5] = 1; r[7] = (byte)part.Length;
            for (int i = 0; i < part.Length; i++) { r[8 + 4 * i] = (byte)part[i].Usage; Put(r, 9 + 4 * i, part[i].Color); }
            if (_long is null || !_long.Send(r)) return false;
        }
        foreach (var (u, c) in change) _shown[u] = c;
        return CallFeature(0x8080, 5) is not null;
    }

    internal static int Zone(int usage) => usage >= 0xE0 ? usage - 0xE0 + 104 : usage - 3;
    private static void Put(byte[] r, int at, int c) { r[at] = (byte)(c >> 16); r[at + 1] = (byte)(c >> 8); r[at + 2] = (byte)c; }

    private bool PaintZones(List<(int Usage, int Color)> change)
    {
        bool any = false; var ones = new List<(int Usage, int Color)>();
        foreach (var g in change.GroupBy(x => x.Color))
        {
            if (g.Count() < 5) { ones.AddRange(g); continue; }
            foreach (var part in g.Chunk(13)) { var p = new byte[3 + part.Length]; Put(p, 0, g.Key); for (int i = 0; i < part.Length; i++) p[3 + i] = (byte)Zone(part[i].Usage); any |= CallFeature(0x8081, 6, p) is not null; }
        }
        foreach (var part in ones.Chunk(4)) { var p = new byte[4 * part.Length]; for (int i = 0; i < part.Length; i++) { p[4 * i] = (byte)Zone(part[i].Usage); Put(p, 4 * i + 1, part[i].Color); } any |= CallFeature(0x8081, 1, p) is not null; }
        foreach (var (u, c) in change) _shown[u] = c;
        return CallFeature(0x8081, 7, 0) is not null && any;
    }

    internal static bool Near(int a, int b) => Math.Abs((a >> 16 & 255) - (b >> 16 & 255)) + Math.Abs((a >> 8 & 255) - (b >> 8 & 255)) + Math.Abs((a & 255) - (b & 255)) < 12;
    /// <summary>Where the still colour is in each zone; it takes many questions, so only the first time.</summary>
    private List<(byte Zone, byte Effect)>? _still;

    /// <summary>One still colour in every zone, until it is switched off: it isn't stored.</summary>
    private bool PlainColor(int c)
    {
        bool ok = false; byte r = (byte)(c >> 16), g = (byte)(c >> 8), b = (byte)c; var found = _still ?? Still(); if (found.Count > 0) _still = found;
        foreach (var (z, e) in found) ok |= (Has(0x8071) ? CallFeature(0x8071, 1, z, e, r, g, b, 0, 0, 0, 0, 0, 0, 0, 1) : CallFeature(0x8070, 3, z, e, r, g, b, 0, 0, 0, 0, 0, 0, 0, 0)) is not null;
        return ok;
    }
    private List<(byte, byte)> Still()
    {
        var l = new List<(byte, byte)>();
        if (CallFeature(0x8071, 0, 0xFF, 0xFF, 0) is { } n)
            for (byte z = 0; z < Math.Min((int)n[2], 8); z++)
                if (CallFeature(0x8071, 0, z, 0xFF, 0) is { } i) for (byte e = 0; e < Math.Min((int)i[4], 16); e++)
                    if (CallFeature(0x8071, 0, z, e, 0) is { } x && (x[2] << 8 | x[3]) == 1) { l.Add((z, e)); break; }
        if (!Has(0x8071) && CallFeature(0x8070, 0) is { } m)
            for (byte z = 0; z < Math.Min((int)m[0], (byte)8); z++)
                if (CallFeature(0x8070, 1, z, 0xFF, 0) is { } i) for (byte e = 0; e < Math.Min((int)i[3], 16); e++)
                    if (CallFeature(0x8070, 2, z, e, 0) is { } x && (x[2] << 8 | x[3]) == 1) { l.Add((z, e)); break; }
        return l;
    }

    public override void ReleaseLights() { if (!_ours) return; _ours = false; _shown.Clear(); CallFeature(0x8071, 5, 1, 0, 0); CallFeature(0x8070, 8, 0); TakeControl(false); }

    private static readonly (int Mv, int Pct)[] Curve = { (4186, 100), (4067, 90), (3989, 80), (3922, 70), (3859, 60), (3811, 50), (3778, 40), (3751, 30), (3717, 20), (3671, 10), (3646, 5), (3500, 0) };
    internal static int FromMillivolts(int mv)
    {
        if (mv >= Curve[0].Mv) return 100;
        for (int i = 1; i < Curve.Length; i++)
            if (mv >= Curve[i].Mv) return Curve[i].Pct + (Curve[i - 1].Pct - Curve[i].Pct) * (mv - Curve[i].Mv) / (Curve[i - 1].Mv - Curve[i].Mv);
        return 0;
    }

    public override int? Dpi()
    {
        if (CallFeature(0x2201, 2, 0) is { } a) { int v = a[1] << 8 | a[2]; return v != 0 ? v : a[3] << 8 | a[4]; }
        if (CallFeature(0x2202, 5, 0) is { } e) return e[1] << 8 | e[2];
        return null;
    }

    /// <summary>The settings stored in the mouse win until it is told that the PC is in charge.</summary>
    public override bool TakeControl(bool take) => !Has(0x8100) || CallFeature(0x8100, 1, take ? (byte)2 : (byte)1) is not null;

    /// <summary>0 low, 1 medium, 2 high; null when it can't be changed.</summary>
    public override int? LiftOff() => CallFeature(0x2202, 5, 0) is { } e && e[9] <= 2 ? e[9] : null;

    public override bool SetDpi(int dpi, int liftOff = -1)
    {
        byte h = (byte)(dpi >> 8), l = (byte)dpi;
        if (Has(0x2201)) return CallFeature(0x2201, 3, 0, h, l) is not null;
        // Both axes; the lift-off distance goes back exactly as it was read.
        return CallFeature(0x2202, 5, 0) is { } now && CallFeature(0x2202, 6, 0, h, l, h, l, liftOff is >= 0 and <= 2 ? (byte)liftOff : now[9]) is not null;
    }

    /// <summary>Reports per second. Newer mice (0x8061) number the steps from 125 upwards, doubling
    /// each time; older ones give the milliseconds between reports.</summary>
    public override int? Rate()
    {
        if (CallFeature(0x8061, 2, Link) is { } e) return 125 << Math.Min((int)e[0], 6);
        return CallFeature(0x8060, 1) is { } a && a[0] > 0 ? 1000 / a[0] : null;
    }

    /// <summary>The newest mice keep one rate for the cable (0) and another for the air (1).</summary>
    private byte Link => _slot == 0xFF ? (byte)0 : (byte)1;
    /// <summary>What the mouse says about its rates, for the log.</summary>
    public string RateFacts() => !Has(0x8061) ? "" : string.Join(", ", new (int F, byte A)[] { (0, 0), (0, 1), (1, 0), (1, 1), (2, 0), (2, 1) }.Select(q => $"{q.F}/{q.A}=" + (CallFeature(0x8061, q.F, q.A) is { } a ? Convert.ToHexString(a.AsSpan(0, 4)) : "-")));

    public override int[] Rates()
    {
        if (CallFeature(0x8061, 1, Link) is { } e) { int bits = e[0] << 8 | e[1]; return Enumerable.Range(0, 7).Where(i => (bits & 1 << i) != 0).Select(i => 125 << i).ToArray(); }
        return Has(0x8060) ? new[] { 125, 250, 500, 1000 } : Array.Empty<int>();
    }

    public override bool SetRate(int hz)
    {
        if (Has(0x8061)) { int step = 0; while (125 << step < hz && step < 6) step++; return CallFeature(0x8061, 3, (byte)step) is not null; }
        return CallFeature(0x8060, 2, (byte)(1000 / Math.Clamp(hz, 125, 1000))) is not null;
    }

    public override void Dispose() { if (!Gone) ReleaseLights(); }
}
