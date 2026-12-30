using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Veletapp.Devices;

/// <summary>Razer mice and keyboards. They take 90-byte settings reports; what each command means
/// comes from the OpenRazer project (GPL). Written from its sources, never tried on a real one.</summary>
internal sealed class RazerDevice : Peripheral
{
    public const int Vendor = 0x1532, Size = 91;
    public override string Maker => "Razer";
    public int Product { get; }
    private byte _id = 0x1F; private readonly Model _m; private readonly bool _fast; private bool? _new; private int _shown;

    internal sealed record Model(bool Mouse, int Rows, int Cols, int MaxDpi, string Name);
    internal static readonly Dictionary<int, Model> Models = Table.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(l => l.Split(' ', 6))
        .ToDictionary(p => Convert.ToInt32(p[0], 16), p => new Model(p[1] == "M", int.Parse(p[2]), int.Parse(p[3]), int.Parse(p[4]), p[5]));

    /// <summary>The mice whose lights are a few loose ones, each with its number: 0 all, 1 wheel, 4 logo, 5 the rest.</summary>
    internal static readonly Dictionary<int, byte[]> Loose = new (byte[] Leds, int[] Mice)[]
    {
        (new byte[] { 4, 1 }, new[] { 0x0071, 0x0043, 0x0037, 0x005B, 0x0054, 0x006E }), (new byte[] { 4 }, new[] { 0x006A, 0x006B, 0x0098, 0x0091, 0x00A3 }), (new byte[] { 5 }, new[] { 0x0048 }),
        (new byte[] { 1 }, new[] { 0x0025, 0x0024, 0x001F, 0x00B9 }), (new byte[] { 5, 1 }, new[] { 0x003E, 0x003F }), (new byte[] { 0 }, new[] { 0x00AF, 0x00B0, 0x00DA, 0x00DB, 0x00C7, 0x00C8, 0x00D0, 0x00D1 }),
    }.SelectMany(x => x.Mice.Select(m => (m, x.Leds))).ToDictionary(x => x.m, x => x.Leds);
    private int _rest = -1; private long _painted;

    /// <summary>One still colour in each of those lights, without storing it.</summary>
    private bool PaintLoose(byte[] leds, int c)
    {
        long now = Environment.TickCount64; if (c == _rest && now - _painted < 10000 || now - _painted < 90) return true; byte r = (byte)(c >> 16), g = (byte)(c >> 8), b = (byte)c; bool ok = true;
        foreach (byte l in leds)
        {
            if (_new != false && Ask(0x0F, 2, 9, 0, l, 1, 0, 0, 1, r, g, b) is not null) { _new = true; continue; }
            if (_new == true) { ok = false; continue; }
            // The older language: switch it on, its colour, and that it stays still.
            if (_rest < 0) { Ask(3, 0, 3, 0, l, 1); Ask(3, 2, 3, 0, l, 0); }
            if (Ask(3, 1, 5, 0, l, r, g, b) is not null) _new = false; else ok = false;
        }
        if (ok) { _rest = c; _painted = now; } return ok;
    }

    public static bool IsChannel(HidInfo i) => i.Vendor == Vendor && i.FeatureLength == Size && Models.ContainsKey(i.Product);

    private RazerDevice(HidPort p, HidInfo i, byte id) : base(p)
    {
        _id = id; Product = i.Product; _m = Models[i.Product]; Name = "Razer " + _m.Name; Kind = _m.Mouse ? DeviceKind.Raton : DeviceKind.Teclado;
        HasBattery = Ask(7, 0x80, 2) is { } b && b[1] > 0; HasDpi = _m.Mouse && Ask(4, 0x85, 7, 0) is not null;
        _fast = Ask(0, 0xC0, 1) is not null; HasRate = _m.Mouse && (_fast || Ask(0, 0x85, 1) is not null);
        Lights = _m.Rows * _m.Cols == 0 ? Loose.ContainsKey(Product) ? LightKind.Whole : LightKind.None : _m.Mouse || _m.Rows == 1 ? LightKind.Whole : LightKind.Keys;
    }

    /// <summary>Every family answers to its own number: the one that gets an answer is the right one.</summary>
    public static RazerDevice? Try(HidPort p, HidInfo i, Action<string> say)
    {
        foreach (byte id in new byte[] { 0x1F, 0x3F, 0xFF, 0x9F })
            if (Exchange(p, id, 0, 0x81, 2, Array.Empty<byte>()) is { } v) { say($"[Razer] {i.Product:X4}: programa {v[0]}.{v[1]:00}, número {id:X2}"); return new RazerDevice(p, i, id); }
        return null;
    }

    // ---- messages ------------------------------------------------------------------------------

    internal static byte[] Report(byte id, byte group, byte command, byte size, params byte[] args)
    {
        var r = new byte[Size]; r[2] = id; r[6] = size; r[7] = group; r[8] = command; args.CopyTo(r, 9);
        for (int i = 3; i < 89; i++) r[89] ^= r[i]; return r;
    }
    /// <summary>What it answers, without the header; null = it can't, or it is asleep.</summary>
    private static byte[]? Exchange(HidPort p, byte id, byte group, byte command, byte size, byte[] args)
    {
        var a = p.Settings(Report(id, group, command, size, args), r => r[7] == group && r[8] == command && r[1] != 1 && r[1] != 0, 120);
        return a is not null && a[1] == 2 ? a.AsSpan(9, 80).ToArray() : null;
    }
    private byte[]? Ask(byte group, byte command, byte size, params byte[] args) => Exchange(Port, _id, group, command, size, args);

    // ---- battery, sensitivity and rate ---------------------------------------------------------

    public override bool HasBattery { get; }
    public override (int Percent, bool Charging)? Battery() => Ask(7, 0x80, 2) is { } b ? ((int)Math.Round(b[1] / 2.55), Ask(7, 0x84, 2) is { } c && c[1] == 1) : null;
    public override bool Alive() => !Gone && Ask(0, 0x81, 2) is not null;

    public override bool HasDpi { get; }
    public override int MaxDpi => _m.MaxDpi > 0 ? _m.MaxDpi : 16000;
    public override int? Dpi() => Ask(4, 0x85, 7, 0) is { } a ? a[1] << 8 | a[2] : null;
    public override bool SetDpi(int dpi, int liftOff = -1)
    {
        dpi = Math.Clamp(dpi, 100, MaxDpi); if (Dpi() == dpi) return true;
        byte h = (byte)(dpi >> 8), l = (byte)dpi; return Ask(4, 5, 7, 1, h, l, h, l) is not null;
    }

    private static readonly (int Hz, byte Code)[] Slow = { (125, 8), (500, 2), (1000, 1) }, Fast = { (125, 0x40), (500, 0x10), (1000, 8), (2000, 4), (4000, 2), (8000, 1) };
    public override bool HasRate { get; }
    public override int[] Rates() => (_fast ? Fast : Slow).Select(r => r.Hz).ToArray();
    public override int? Rate()
    {
        var a = _fast ? Ask(0, 0xC0, 1) : Ask(0, 0x85, 1); if (a is null) return null; byte code = a[_fast ? 1 : 0];
        int hz = (_fast ? Fast : Slow).FirstOrDefault(r => r.Code == code).Hz; return hz > 0 ? hz : null;
    }
    public override bool SetRate(int hz)
    {
        byte code = (_fast ? Fast : Slow).FirstOrDefault(r => r.Hz == hz).Code; if (code == 0) return false;
        return _fast ? Ask(0, 0x40, 2, 0, code) is not null & Ask(0, 0x40, 2, 1, code) is not null : Ask(0, 5, 1, code) is not null;
    }

    // ---- lights --------------------------------------------------------------------------------

    /// <summary>Which key sits at each place of the light matrix, by its number in the keyboard standard.</summary>
    internal static readonly byte[][] Places =
    {
        new byte[] { 0, 0x29, 0, 0x3A, 0x3B, 0x3C, 0x3D, 0x3E, 0x3F, 0x40, 0x41, 0x42, 0x43, 0x44, 0x45, 0x46, 0x47, 0x48, 0, 0, 0, 0 },
        new byte[] { 0, 0x35, 0x1E, 0x1F, 0x20, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x2D, 0x2E, 0x2A, 0x49, 0x4A, 0x4B, 0x53, 0x54, 0x55, 0x56 },
        new byte[] { 0, 0x2B, 0x14, 0x1A, 0x08, 0x15, 0x17, 0x1C, 0x18, 0x0C, 0x12, 0x13, 0x2F, 0x30, 0x31, 0x4C, 0x4D, 0x4E, 0x5F, 0x60, 0x61, 0x57 },
        new byte[] { 0, 0x39, 0x04, 0x16, 0x07, 0x09, 0x0A, 0x0B, 0x0D, 0x0E, 0x0F, 0x33, 0x34, 0x32, 0x28, 0, 0, 0, 0x5C, 0x5D, 0x5E, 0 },
        new byte[] { 0, 0xE1, 0x64, 0x1D, 0x1B, 0x06, 0x19, 0x05, 0x11, 0x10, 0x36, 0x37, 0x38, 0, 0xE5, 0, 0x52, 0, 0x59, 0x5A, 0x5B, 0x58 },
        new byte[] { 0, 0xE0, 0xE3, 0xE2, 0x2C, 0x2C, 0x2C, 0x2C, 0x2C, 0x2C, 0x2C, 0xE6, 0, 0x65, 0xE4, 0x50, 0x51, 0x4F, 0, 0x62, 0x63, 0 },
    };

    internal static byte[] Row(int row, int cols, bool old, Func<int, int?> key, int rest)
    {
        int at = old ? 4 : 5; var a = new byte[80]; if (old) { a[0] = 0xFF; a[1] = (byte)row; a[3] = (byte)(cols - 1); } else { a[2] = (byte)row; a[4] = (byte)(cols - 1); }
        for (int c = 0; c < cols; c++) { int u = Places[row][c], rgb = (u > 0 ? key(u) : null) ?? rest; a[at + c * 3] = (byte)(rgb >> 16); a[at + 1 + c * 3] = (byte)(rgb >> 8); a[at + 2 + c * 3] = (byte)rgb; }
        return a;
    }

    public override bool Paint(Func<int, int?> key, int rest)
    {
        if (Loose.TryGetValue(Product, out var loose)) return PaintLoose(loose, rest);
        Func<int, int?> k = Lights == LightKind.Whole ? _ => rest : key;
        // The newer language first; from then on only one row in forty is asked whether it arrived.
        if (_new is null) { if (Ask(0x0F, 3, 0x47, Row(0, _m.Cols, false, k, rest)) is not null) _new = true; else if (Ask(3, 0x0B, 0x46, Row(0, _m.Cols, true, k, rest)) is not null) _new = false; else return false; }
        bool ok = true, check = _shown++ % 40 == 0;
        for (int r = 0; r < _m.Rows; r++)
        {
            var a = Row(r, _m.Cols, _new == false, k, rest); var (g, c, s) = _new == true ? ((byte)0x0F, (byte)3, (byte)0x47) : ((byte)3, (byte)0x0B, (byte)0x46);
            if (check && r == 0) ok = Ask(g, c, s, a) is not null; else ok &= Port.Settings(Report(_id, g, c, s, a));
        }
        return ok & Port.Settings(_new == true ? Report(_id, 0x0F, 2, 0x0C, 0, 0, 8) : Report(_id, 3, 0x0A, 2, 5, 1));
    }
    public override void ReleaseLights()
    {
        if (Loose.TryGetValue(Product, out var loose)) { foreach (byte l in loose) if (_new == true) Ask(0x0F, 2, 6, 0, l, 3); else if (_new == false) Ask(3, 2, 3, 0, l, 4); _rest = -1; return; }
        if (_new == true) Ask(0x0F, 2, 6, 1, 0, 3); else if (_new == false) Ask(3, 0x0A, 1, 4);
    }

    /// <summary>Number, mouse or keyboard, rows and columns of lights, highest DPI, name.</summary>
    private const string Table = """
        0111 K 0 0 0 Nostromo
        0201 K 0 0 0 Tartarus
        0208 K 0 0 0 Tartarus Chroma
        022B K 4 6 0 Tartarus V2
        0244 K 1 21 0 Tartarus Pro
        0113 K 0 0 0 Orbweaver
        0207 K 5 22 0 Orbweaver Chroma
        010D K 0 0 0 BlackWidow Ultimate 2012
        011B K 0 0 0 BlackWidow (Classic)
        010E K 0 0 0 BlackWidow Stealth Edition
        011A K 0 0 0 BlackWidow Ultimate 2013
        011C K 0 0 0 BlackWidow Tournament Edition 2014
        025A K 6 22 0 BlackWidow V3 Pro
        025C K 6 22 0 BlackWidow V3 Pro
        02D7 K 6 18 0 BlackWidow V4 Tenkeyless HyperSpeed
        02D5 K 6 18 0 BlackWidow V4 Tenkeyless HyperSpeed
        02D4 K 6 18 0 BlackWidow V4 Low-profile Tenkeyless HyperSpeed
        02D2 K 6 18 0 BlackWidow V4 Low-profile Tenkeyless HyperSpeed
        0203 K 6 22 0 BlackWidow Chroma
        0221 K 6 22 0 BlackWidow Chroma V2
        0209 K 6 22 0 BlackWidow Tournament Edition Chroma
        0216 K 6 22 0 BlackWidow X Chroma
        026B K 6 18 0 Huntsman V2 Tenkeyless
        026C K 6 22 0 Huntsman V2
        0266 K 6 22 0 Huntsman V2 Analog
        02A6 K 6 22 0 Huntsman V3 Pro
        02A7 K 6 22 0 Huntsman V3 Pro TKL
        02B0 K 5 15 0 Huntsman V3 Pro Mini
        0282 K 5 15 0 Huntsman Mini Analog
        021A K 6 22 0 BlackWidow X Tournament Edition Chroma
        0205 K 6 22 0 Blade Stealth
        0220 K 6 16 0 Blade Stealth (Late 2016)
        0210 K 6 22 0 Blade Pro (Late 2016)
        0224 K 6 16 0 Blade (Late 2016)
        020F K 6 16 0 Blade (QHD)
        0214 K 6 22 0 BlackWidow Ultimate 2016
        0217 K 6 22 0 BlackWidow X Ultimate
        021E K 6 22 0 Ornata Chroma
        025D K 6 22 0 Ornata V2
        02A1 K 1 10 0 Ornata V3
        028F K 1 10 0 Ornata V3
        0294 K 1 1 0 Ornata V3 X
        02A2 K 1 1 0 Ornata V3 X
        02A3 K 1 8 0 Ornata V3 Tenkeyless
        02A5 K 6 16 0 BlackWidow V4 75%
        02CD K 6 16 0 Joro
        0226 K 6 22 0 Huntsman Elite
        0243 K 6 18 0 Huntsman Tournament Edition
        0228 K 6 22 0 BlackWidow Elite
        0227 K 6 22 0 Huntsman
        024E K 6 22 0 BlackWidow V3
        0A24 K 6 18 0 BlackWidow V3 TK
        0258 K 5 16 0 BlackWidow V3 Mini HyperSpeed
        0271 K 5 16 0 BlackWidow V3 Mini HyperSpeed
        02B9 K 5 14 0 BlackWidow V4 Mini HyperSpeed
        02BA K 5 14 0 BlackWidow V4 Mini HyperSpeed
        022A K 6 22 0 Cynosa Chroma
        022C K 6 22 0 Cynosa Chroma Pro
        025E K 6 22 0 Cynosa V2
        023F K 0 0 0 Cynosa Lite
        0235 K 0 0 0 BlackWidow Lite
        0241 K 6 22 0 BlackWidow 2019
        0237 K 6 22 0 BlackWidow Essential
        021F K 6 22 0 Ornata
        010F K 0 0 0 Anansi
        0202 K 0 0 0 DeathStalker Expert
        0118 K 0 0 0 DeathStalker/DeathStalker Essential
        0204 K 1 12 0 DeathStalker Chroma
        0295 K 6 22 0 DeathStalker V2
        0292 K 6 22 0 DeathStalker V2 Pro
        0290 K 6 22 0 DeathStalker V2 Pro
        0298 K 6 17 0 DeathStalker V2 Pro TKL
        0296 K 6 17 0 DeathStalker V2 Pro TKL
        0211 K 6 22 0 BlackWidow Chroma (Overwatch)
        022D K 6 16 0 Blade Stealth (Mid 2017)
        0225 K 6 22 0 Blade Pro (2017)
        022F K 6 22 0 Blade Pro FullHD (2017)
        0232 K 6 16 0 Blade Stealth (Late 2017)
        0233 K 6 16 0 Blade 15 (2018)
        0240 K 6 16 0 Blade 15 (2018) Mercury
        023B K 0 0 0 Blade 15 (2018) Base Model
        0239 K 0 0 0 Blade Stealth (2019)
        024A K 0 0 0 Blade Stealth (Late 2019)
        0252 K 0 0 0 Blade Stealth (Early 2020)
        0259 K 0 0 0 Blade Stealth (Late 2020)
        026A K 0 0 0 Book (2020)
        023A K 6 16 0 Blade 15 (2019) Advanced
        0245 K 6 16 0 Blade 15 (Mid 2019) Mercury
        0246 K 0 0 0 Blade 15 (Mid 2019) Base Model
        0255 K 0 0 0 Blade Base (Early 2020)
        0268 K 0 0 0 Blade Late 2020 Base
        024C K 6 16 0 Blade Pro (Late 2019)
        024B K 6 16 0 Blade Advanced (Late 2019)
        0256 K 6 16 0 Blade Pro (Early 2020)
        024D K 6 16 0 Blade 15 Studio Edition (2019)
        0234 K 6 16 0 Blade Pro 17 (2019)
        0253 K 6 16 0 Blade 15 Advanced (2020)
        0276 K 6 16 0 Blade 15 Advanced (Mid 2021)
        0279 K 6 16 0 Blade 17 Pro (Mid 2021)
        0270 K 6 16 0 Blade 14 (2021)
        0257 K 5 15 0 Huntsman Mini
        0269 K 5 15 0 Huntsman Mini JP
        026D K 6 16 0 Blade 15 Advanced (Early 2021)
        026E K 6 16 0 Blade 17 Pro (Early 2021)
        026F K 0 0 0 Blade Base (Early 2021)
        027A K 0 0 0 Blade Base (Early 2022)
        028B K 6 16 0 Blade 17 (2022)
        028C K 6 16 0 Blade 14 (2022)
        028A K 6 16 0 Blade 15 Advanced (Early 2022)
        0287 K 6 22 0 BlackWidow V4
        0293 K 6 22 0 BlackWidow V4 X
        028D K 6 22 0 BlackWidow V4 Pro
        029D K 6 16 0 Blade 14 (2023)
        02B6 K 6 16 0 Blade 14 (2024)
        029E K 6 16 0 Blade 15 (2023)
        029F K 6 16 0 Blade 16 (2023)
        02C6 K 6 17 0 Blade 16 (2025)
        02E0 K 6 17 0 Blade 16 (2026)
        02A0 K 6 16 0 Blade 18 (2023)
        02B8 K 6 16 0 Blade 18 (2024)
        02C5 K 6 16 0 Blade 14 (2025)
        02C7 K 6 19 0 Blade 18 (2025)
        02E1 K 6 19 0 Blade 18 (2026)
        02CF K 6 22 0 Huntsman V3 Pro 8KHz
        02EA K 6 22 0 Huntsman V3 HE Magnetic Tenkeyless 8KHz
        02E3 K 5 16 0 Reclusa X Mini 65%
        008A M 1 1 8500 Viper Mini
        0070 M 1 16 16000 Lancehead Wireless
        006F M 1 16 16000 Lancehead Wireless
        0059 M 1 16 16000 Lancehead
        005A M 1 16 16000 Lancehead
        0071 M 0 0 6400 DeathAdder Essential (White Edition)
        006A M 0 0 7200 Abyssus Elite (D.Va Edition)
        006B M 0 0 7200 Abyssus Essential
        0060 M 1 16 16000 Lancehead Tournament Edition
        0045 M 1 15 16000 Mamba Chroma
        0044 M 1 15 16000 Mamba Chroma
        0046 M 1 16 16000 Mamba Tournament Edition
        0042 M 0 0 0 Abyssus
        002F M 0 0 6400 Imperator 2012
        0032 M 0 0 8200 Ouroboros
        0039 M 0 0 6400 Orochi 2013
        0048 M 0 0 8200 Orochi
        0043 M 0 0 10000 DeathAdder Chroma
        004F M 0 0 2000 DeathAdder 2000
        005F M 0 0 2000 DeathAdder 2000
        0037 M 0 0 6400 DeathAdder 2013
        0050 M 1 3 16000 Naga Hex V2
        0015 M 0 0 5600 Naga
        002E M 0 0 5600 Naga 2012
        0053 M 1 3 16000 Naga Chroma
        0067 M 1 3 16000 Naga Trinity
        0041 M 0 0 5600 Naga Hex
        0036 M 0 0 5600 Naga Hex (Red)
        0034 M 0 0 8200 Taipan
        005C M 1 2 16000 DeathAdder Elite
        004C M 1 21 16000 Diamondback Chroma
        0016 M 0 0 3500 DeathAdder 3.5G
        0029 M 0 0 3500 DeathAdder 3.5G Black
        0025 M 0 0 6400 Mamba 2012
        0024 M 0 0 6400 Mamba 2012
        0073 M 1 16 16000 Mamba Wireless
        0072 M 1 16 16000 Mamba Wireless
        0040 M 0 0 8200 Naga 2014
        0013 M 0 0 4000 Orochi 2011
        005B M 0 0 5000 Abyssus V2
        0020 M 0 0 1800 Abyssus 1800
        005E M 0 0 2000 Abyssus 2000
        0054 M 0 0 3500 DeathAdder 3500
        007A M 1 1 20000 Viper Ultimate
        007B M 1 1 20000 Viper Ultimate
        0078 M 1 1 16000 Viper
        006E M 0 0 6400 DeathAdder Essential
        0098 M 0 0 6400 DeathAdder Essential (2021)
        006C M 1 20 16000 Mamba Elite
        008D M 1 3 20000 Naga Left Handed Edition 2020
        008F M 1 3 20000 Naga Pro
        0090 M 1 3 20000 Naga Pro
        00A7 M 1 3 30000 Naga V2 Pro
        00A8 M 1 3 30000 Naga V2 Pro
        0038 M 0 0 1800 DeathAdder 1800
        0064 M 1 2 16000 Basilisk
        0065 M 1 1 6400 Basilisk Essential
        0086 M 1 14 20000 Basilisk Ultimate
        0088 M 1 14 20000 Basilisk Ultimate
        0085 M 1 2 20000 Basilisk V2
        0099 M 1 11 26000 Basilisk V3
        0084 M 1 1 20000 DeathAdder V2
        007C M 1 1 20000 DeathAdder V2 Pro
        007D M 1 1 20000 DeathAdder V2 Pro
        0062 M 0 0 7200 Atheris
        0083 M 0 0 16000 Basilisk X HyperSpeed
        0094 M 0 0 18000 Orochi V2
        0095 M 0 0 18000 Orochi V2 (Bluetooth)
        00E0 M 0 0 18000 Orochi V2 (2026)
        0096 M 1 2 18000 Naga X
        008C M 1 1 8500 DeathAdder V2 Mini
        0091 M 0 0 20000 Viper 8KHz
        009E M 0 0 30000 Viper Mini SE
        009F M 0 0 30000 Viper Mini SE
        003E M 0 0 8200 Naga Epic Chroma
        003F M 0 0 8200 Naga Epic Chroma
        0077 M 0 0 16000 Pro Click
        0080 M 0 0 16000 Pro Click
        009C M 0 0 14000 DeathAdder V2 X HyperSpeed
        001F M 0 0 5600 Naga Epic
        00A5 M 0 0 30000 Viper V2 Pro
        00A6 M 0 0 30000 Viper V2 Pro
        00AF M 0 0 30000 Cobra Pro
        00B0 M 0 0 30000 Cobra Pro
        00DA M 0 0 26000 Cobra HyperSpeed
        00DB M 0 0 26000 Cobra HyperSpeed
        00B2 M 0 0 30000 DeathAdder V3
        00B6 M 0 0 35000 DeathAdder V3 Pro
        00B7 M 0 0 35000 DeathAdder V3 Pro
        00C2 M 0 0 35000 DeathAdder V3 Pro
        00C3 M 0 0 35000 DeathAdder V3 Pro
        00AA M 1 13 30000 Basilisk V3 Pro
        00AB M 1 13 30000 Basilisk V3 Pro
        00CC M 1 13 35000 Basilisk V3 Pro 35K
        00CD M 1 13 35000 Basilisk V3 Pro 35K
        00D6 M 1 12 35000 Basilisk V3 Pro 35K Phantom Green Edition
        00D7 M 1 12 35000 Basilisk V3 Pro 35K Phantom Green Edition
        00CB M 1 13 35000 Basilisk V3 35K
        00B3 M 0 0 30000 HyperPolling Wireless Dongle
        009A M 0 0 12000 Pro Click Mini
        00A1 M 1 1 8500 DeathAdder V2 Lite
        00A3 M 0 0 8500 Cobra
        00B4 M 0 0 30000 Naga V2 HyperSpeed
        00B8 M 0 0 30000 Viper V3 HyperSpeed
        00B9 M 0 0 18000 Basilisk V3 X HyperSpeed
        00D3 M 1 2 18000 Basilisk Mobile
        00D4 M 1 2 18000 Basilisk Mobile
        00BE M 0 0 45000 DeathAdder V4 Pro
        00BF M 0 0 45000 DeathAdder V4 Pro
        00C0 M 0 0 35000 Viper V3 Pro
        00C1 M 0 0 35000 Viper V3 Pro
        00DE M 0 0 35000 Viper V3 Pro SE
        00DF M 0 0 35000 Viper V3 Pro SE
        00C4 M 0 0 26000 DeathAdder V3 HyperSpeed
        00C5 M 0 0 26000 DeathAdder V3 HyperSpeed
        00C7 M 0 0 30000 Pro Click V2 Vertical Edition
        00C8 M 0 0 30000 Pro Click V2 Vertical Edition
        00D0 M 0 0 30000 Pro Click V2
        00D1 M 0 0 30000 Pro Click V2
        00E5 M 0 0 50000 Viper V4 Pro
        00E6 M 0 0 50000 Viper V4 Pro
""";
}
