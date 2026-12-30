using System;
using System.Collections.Generic;
using System.Linq;

namespace Veletapp.Devices;

/// <summary>What isn't written anywhere in the device: how each Corsair model takes its colours.
/// T: red, green and blue together (then the channel and the length); P: one after another (length);
/// M and H: mouse and headset (number of lights); N and m: the old language (shift of its table).</summary>
internal static class CorsairModels
{
    private const string Table = """
        1BD7 T0392 K65 Pro Mini
        1BCF T0371 K65 RGB Mini
        1BAF T0371 K65 RGB Mini
        1BC3 T0371 K65 RGB Mini
        1BB6 T0371 K70 Pro Mini
        1BFD T0371 K70 Core RGB
        1BFF T0371 K70 Core RGB
        2B0A T0371 K70 Core RGB
        2B01 T0377 K70 Core TKL
        2B02 T0371 K70 Core TKL
        2B14 T0395 K70 Pro TKL
        1BB9 T0389 K70 RGB TKL CS
        1B73 T0389 K70 RGB TKL
        1B3D x K55 RGB
        1BFE T035 K55 Core RGB
        2B05 T035 K55 Core RGB
        2B20 T029 K55 Core TKL RGB
        1BA4 P18 K55 Pro RGB
        1BA1 P411 K55 RGB Pro XT
        1B6E P411 K57 RGB Wireless
        1BA0 P411 K60 RGB Pro
        1BAD P411 K60 RGB Pro LP
        1BC0 T0428 K70 Max
        1BC4 T0428 K70 Pro
        1BC6 T0428 K70 Pro
        1BB3 T0428 K70 Pro
        1BD4 T0428 K70 Pro
        1B36 N0 K70 Lux
        1B33 N0 K70 Lux RGB
        1B38 N0 K70 RGB Rapidfire
        1B13 N0 K70 RGB
        1B49 N0 K70 RGB MK2
        1B55 N0 K70 RGB MK2
        1B6B N0 K70 RGB MK2
        1B17 N0 K65 RGB
        1B39 N0 K65 RGB Rapidfire
        1B48 N0 Strafe RGB MK2
        1B20 N0 Strafe RGB
        2B10 T0371 K65 Plus Wireless
        2B11 T0371 K65 Plus Wireless
        2B23 T0371 K65 Plus Wireless
        1B11 x K95
        1B2D N1 K95 Platinum
        1B89 P468 K95 Platinum XT
        1B4F N0 K68 RGB
        1BAB T0413 K100 Air
        1B7C T0581 K100
        1BC5 T0581 K100
        1B7D T0581 K100
        2B04 T0440 Makr 75
        2B0C T1440 Galleon 100 SD
        2B0E T1413 Vanguard 96 Pro
        2B0D T1413 Vanguard 96
        2B0F T1413 Vanguard 96 Wireless
        2B21 T1434 Vanguard 99 Air
        2B31 T0413 Clipper Mini Pro 60
        1B93 M1 Katar Pro
        1BAC M1 Katar Pro XT
        1B5D m Ironclaw RGB
        1B4B m Dark Core RGB SE
        1B4C M6 Ironclaw RGB Wireless
        2B32 M6 Ironclaw Wireless SE
        1BB8 M15 Nightsabre Wireless
        1BE3 M5 Scimitar RGB Elite
        1B3E m Scimitar Pro RGB
        1B1E m Scimitar RGB
        1B8B m Scimitar RGB Elite
        1BDB M4 Scimitar RGB Elite Wireless
        2B22 M4 Scimitar Elite Wireless SE
        2B03 M1 M55
        1B70 M2 M55 RGB Pro
        1B94 M1 Katar Pro Wireless
        1B7E M12 Dark Core RGB Pro SE
        1B80 M12 Dark Core RGB Pro
        1BF0 M2 M75
        1BF1 M2 M75 Wireless
        2B08 M2 M75 Wireless
        1BF2 M1 M75 Air Wireless
        1B9E M3 M65 RGB Ultra
        1BB5 M2 M65 RGB Ultra Wireless
        1BD6 M2 M65 RGB Ultra Wireless
        1B5A m M65 RGB Elite
        1B2E m M65 Pro RGB
        1B75 m Harpoon RGB Pro
        1B5E M2 Harpoon
        2B2E M2 Harpoon V2
        1B5C m Nightsword RGB
        1B74 m Glaive RGB Pro
        1B34 m Glaive RGB
        1B98 M4 Sabre RGB Pro Wireless
        1B79 M5 Sabre RGB Pro
        1B7A M1 Sabre Pro CS
        2B1C M3 Nightsword V2
        2B43 M1 Sabre V3 Pro
        1BB2 M13 Darkstar RGB Wireless
        0A62 H3 Virtuoso RGB Wireless XT
        0A43 H3 Virtuoso
        0A41 H3 Virtuoso
        0A88 H1 HS80 RGB Usb
        0A69 H3 HS80 RGB Wireless
        0A3D H3 Virtuoso SE
        0A3F H3 Virtuoso SE
        1BFB M1 M55 Wireless
""";
    private static readonly Dictionary<int, (string Name, string How)> All = Table.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(l => l.Split(' ', 3)).ToDictionary(p => Convert.ToInt32(p[0], 16), p => (p[2], p[1]));
    public static (string Name, string How)? Find(int product) => All.TryGetValue(product, out var m) ? m : null;

    /// <summary>Key number to light, in the keyboards that speak the old language.</summary>
    public static readonly Dictionary<int, int> OldKeys = (
        "41:0 58:12 59:24 60:36 61:48 62:60 63:72 64:84 65:96 66:108 67:120 68:132 69:6 70:18 71:30 72:42 53:1 30:13 31:25 32:37 33:49 34:61 35:73 36:85 37:97 38:109 39:121 45:133 46:7 42:31 73:54 74:66 75:78 83:80 84:92 85:104 86:116 43:2 20:14 26:26 8:38 21:50 23:62 28:74 24:86 12:98 18:110 19:122 47:134 48:90 49:102 76:43 77:55 78:67 95:9 96:21 97:33 87:128 57:3 4:15 22:27 7:39 9:51 10:63 11:75 13:87 14:99 15:111 51:123 52:135 50:114 40:126 92:57 93:69 94:81 225:4 100:16 29:28 27:40 6:52 25:64 5:76 17:88 16:100 54:112 55:124 56:136 229:79 82:103 89:93 90:105 91:117 88:140 224:5 227:17 226:29 44:53 230:89 231:101 101:113 228:91 80:115 81:127 79:139 98:129 99:141"
        ).Split(' ').Select(p => p.Split(':')).ToDictionary(p => int.Parse(p[0]), p => int.Parse(p[1]));
}

/// <summary>Corsair's older mice and keyboards (K70 RGB, Strafe, M65, Scimitar Pro...). They only listen,
/// so nothing about them can be read. Only the lights are taken over: keys and buttons stay as they are.</summary>
internal sealed class CorsairOld : Peripheral
{
    private readonly int _shift; private readonly bool _keys; private bool _ours; private byte[]? _last; private long _at;
    public override string Maker => "Corsair";
    public static bool IsChannel(HidInfo i) => i.Vendor == CorsairDevice.Vendor && i.UsagePage is 0xFFC2 && i.OutLength == 65 && CorsairModels.Find(i.Product)?.How[0] is 'N' or 'm';

    public CorsairOld(HidPort p, HidInfo i) : base(p)
    {
        var m = CorsairModels.Find(i.Product)!.Value; Name = "Corsair " + m.Name; _keys = m.How[0] == 'N'; _shift = _keys ? m.How[1] - '0' : 0;
        Kind = _keys ? DeviceKind.Teclado : DeviceKind.Raton; Lights = _keys ? LightKind.Keys : LightKind.Whole;
    }

    private bool Say(params byte[] b) { var r = new byte[65]; b.CopyTo(r, 1); return Port.Send(r); }

    public override bool Paint(Func<int, int?> key, int rest)
    {
        if (!_ours) { if (!Say(7, 5, 2, 0, _keys ? (byte)3 : (byte)1)) return false; _ours = true; _last = null; }
        byte[] now;
        if (!_keys)
        {
            now = new byte[4 + 6 * 4]; now[0] = 7; now[1] = 0x22; now[2] = 6; now[3] = 1;
            for (int z = 0; z < 6; z++) { now[4 + 4 * z] = (byte)(z + 1); now[5 + 4 * z] = (byte)(rest >> 16); now[6 + 4 * z] = (byte)(rest >> 8); now[7 + 4 * z] = (byte)rest; }
        }
        else now = Picture(_shift, key, rest);
        if (_last is not null && now.AsSpan().SequenceEqual(_last) && Environment.TickCount64 - _at < 3000) return true;
        _last = now; _at = Environment.TickCount64;
        if (!_keys) return Say(now);
        for (int c = 0; c < 3; c++)
        {
            for (int k = 0; k < 3; k++) { int n = Math.Min(60, 168 - 60 * k); var m = new byte[4 + n]; m[0] = 0x7F; m[1] = (byte)(k + 1); m[2] = (byte)n; Array.Copy(now, 168 * c + 60 * k, m, 4, n); if (!Say(m)) return false; }
            if (!Say(7, 0x28, (byte)(c + 1), 3, c == 2 ? (byte)2 : (byte)1)) return false;
        }
        return true;
    }

    internal static byte[] Picture(int shift, Func<int, int?> key, int rest)
    {
        var d = new byte[504]; for (int i = 0; i < 168; i++) Put(i, rest);
        foreach (var (u, led) in CorsairModels.OldKeys) if (key(u) is int c) Put(led + shift, c);
        return d;
        void Put(int i, int c) { d[i] = (byte)(c >> 16); d[168 + i] = (byte)(c >> 8); d[336 + i] = (byte)c; }
    }

    public override void ReleaseLights() { if (_ours) Say(7, 5, 1, 0, _keys ? (byte)3 : (byte)1); _ours = false; }
    public override void Dispose() { if (!Gone) ReleaseLights(); }
}

/// <summary>Corsair's Void and HS70 wireless headsets: they have a language of their own.</summary>
internal sealed class CorsairVoid : Peripheral
{
    public override string Maker => "Corsair"; public override bool HasBattery => true;
    public static bool IsChannel(HidInfo i) => i.Vendor == CorsairDevice.Vendor && i.UsagePage == 0xFFC5 && i.Usage == 1 && i.OutLength >= 2;
    public CorsairVoid(HidPort p, HidInfo i) : base(p) { Name = i.Name.Length > 0 ? i.Name.Replace("CORSAIR", "Corsair").Replace("Gaming Dongle", "").Replace("USB Adapter", "").Trim() : "Corsair Void"; Kind = DeviceKind.Auriculares; Lights = i.Product is 0x0A51 or 0x0A55 ? LightKind.Whole : LightKind.None; }
    private bool _ours; private int _rest = -1; private long _painted;
    /// <summary>Red, green and blue of each side, each with its number.</summary>
    internal static byte[] Colour(int c) { byte r = (byte)(c >> 16), g = (byte)(c >> 8), b = (byte)c; return new byte[] { 0xCB, 6, 0x1C, r, 0x1D, r, 0x16, g, 0x18, g, 0x17, b, 0x19, b }; }
    public override bool Paint(Func<int, int?> key, int rest)
    {
        if (!_ours) { if (!Port.Send(new byte[] { 0xC8, 1, 0 })) return false; Port.Send(new byte[] { 0xC9, 0x64 }); Port.Send(new byte[] { 0xC9, 0x66 }); _ours = true; }
        long now = Environment.TickCount64; if (rest == _rest && now - _painted < 30000) return true; _rest = rest; _painted = now; return Port.Send(Colour(rest));
    }
    public override void ReleaseLights() { if (_ours) Port.Send(new byte[] { 0xC8, 0, 0 }); _ours = false; _rest = -1; }
    public override (int Percent, bool Charging)? Battery() => Port.Ask(new byte[] { 0xC9, 0x64 }, a => a.Length >= 5 && a[0] == 0x64, 500) is { } a ? Read(a) : null;
    internal static (int, bool)? Read(byte[] a) => a[4] is 1 or 2 or 4 or 5 ? (Math.Min(a[2] & 0x7F, 100), a[4] >= 4) : null;
    public override bool Alive() => Battery() is not null;
}

/// <summary>Logitech's newest headsets (PRO X 2 and family) wrap every message for the headset inside one for its receiver.</summary>
internal sealed class LogitechHeadset : Peripheral
{
    private const byte Me = 1; private byte _bridge; private readonly Dictionary<int, byte> _features = new();
    public override string Maker => "Logitech"; public override bool HasBattery => true;
    public static bool IsChannel(HidInfo i) => i.Vendor == LogitechDevice.Vendor && i.UsagePage == 0xFFA0 && i.Usage == 1 && i.OutLength == 64;
    private LogitechHeadset(HidPort p, HidInfo i) : base(p) { Name = i.Name.Length > 0 ? i.Name : "Auriculares Logitech"; Kind = DeviceKind.Auriculares; }

    public static LogitechHeadset? Try(HidPort p, HidInfo i, Action<string> log)
    {
        var h = new LogitechHeadset(p, i); if (h.Direct(0, 0, 0, 3) is not { Length: > 0 } b || b[0] == 0) return null;
        h._bridge = b[0]; if (h.Battery() is null) return null; log($"[Logitech] {h.Name} (auriculares, {i.Product:X4})"); return h;
    }

    private static byte[] Wrap(byte[] m) { var r = new byte[64]; r[0] = 0x51; r[1] = (byte)(m.Length + 1); m.CopyTo(r, 3); return r; }
    private byte[]? Direct(byte feature, byte function, params byte[] args) => Port.Ask(Wrap(new[] { feature, (byte)(function << 4 | Me) }.Concat(args).ToArray()), a => a.Length > 5 && a[0] == 0x51 && a[3] == feature && a[4] == (function << 4 | Me), 300) is { } r ? r[5..] : null;

    /// <summary>A message inside a message: the receiver passes it on and its answer comes back the same way.</summary>
    private byte[]? Inner(byte feature, byte function, params byte[] args)
    {
        var sub = new byte[] { 0, feature, (byte)(function << 4 | Me) }.Concat(args).ToArray();
        var m = new byte[] { _bridge, 1 << 4 | Me, (byte)(sub.Length >> 8 & 15), (byte)sub.Length }.Concat(sub).ToArray();
        return Port.Ask(Wrap(m), a => a.Length > 12 && a[0] == 0x51 && a[3] == _bridge && a[7] == 0 && a[8] == feature && a[9] == (function << 4 | Me), 700) is { } r ? r[10..] : null;
    }
    private byte[]? Call(int id, byte function, params byte[] args)
    {
        if (!_features.TryGetValue(id, out byte i)) { if (Inner(0, 0, (byte)(id >> 8), (byte)id) is not { } f || f[0] == 0) return null; _features[id] = i = f[0]; }
        return Inner(i, function, args);
    }
    public override (int Percent, bool Charging)? Battery() => Call(0x0104, 0) is { } a && a[0] <= 100 ? (a[0], a[2] is 1 or 2) : null;
    public override bool Alive() => Battery() is not null;
    public override int? Sleep() => Call(0x0108, 0) is { } a ? a[0] : null;
    public override bool SetSleep(int minutes) => Call(0x0108, 0) is { } a && Call(0x0108, 1, (byte)Math.Clamp(minutes, 0, 90), a[1], a[2]) is not null;
}
