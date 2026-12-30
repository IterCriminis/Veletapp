using System;
using System.Collections.Generic;
using System.Linq;

namespace Veletapp.Devices;

/// <summary>SteelSeries' wireless headsets, only their battery, and mice, also their lights. What each model answers comes
/// from HeadsetControl (GPL) and rivalcfg (WTFPL). Never tried on a real one.</summary>
internal sealed class SteelSeriesDevice : Peripheral
{
    public const int Vendor = 0x1038;
    public override string Maker => "SteelSeries"; public override bool HasBattery => true;
    public int Product { get; } private readonly string _how;

    /// <summary>Ways of asking: "" how, then its numbers and names.</summary>
    internal static readonly Dictionary<int, (string How, string Name)> Models = ("""
        siete 1260 Arctis 7
        siete 12AD Arctis 7
        siete 1252 Arctis Pro
        siete 1280 Arctis Pro
        uno 12B3 Arctis 1 Wireless
        uno 12B6 Arctis 1 Wireless
        uno 12D7 Arctis 7X
        uno 12D5 Arctis 7P
        mas 220E Arctis 7+
        mas 2212 Arctis 7P+
        mas 2216 Arctis 7X+
        mas 2236 Arctis 7+
        nova 2202 Arctis Nova 7
        nova 2206 Arctis Nova 7X
        nova 223A Arctis Nova 7
        nova 227A Arctis Nova 7
        nova 22A4 Arctis Nova 7X
        nova% 22A1 Arctis Nova 7
        nova% 227E Arctis Nova 7
        nova% 2258 Arctis Nova 7X
        nova% 229E Arctis Nova 7X
        nova% 22AD Arctis Nova 7X
        nova% 22A9 Arctis Nova 7
        nova% 22A5 Arctis Nova 7X
        cinco 2232 Arctis Nova 5
        cinco 2253 Arctis Nova 5X
        cinco 2269 Arctis Nova 3P
        cinco 226D Arctis Nova 3X
        pro 12E0 Arctis Nova Pro Wireless
        pro 12E5 Arctis Nova Pro Wireless
        aire 1838 Aerox 3 Wireless
        aire 1878 Aerox 3 Wireless
        aire 1852 Aerox 5 Wireless
        aire 185C Aerox 5 Wireless
        aire 1860 Aerox 5 Wireless
        aire 1858 Aerox 9 Wireless
        aire 1874 Aerox 9 Wireless
        aire 1840 Prime Wireless
        aire 1848 Prime Mini Wireless
        cable 183A Aerox 3 Wireless
        cable 187A Aerox 3 Wireless
        cable 1854 Aerox 5 Wireless
        cable 185E Aerox 5 Wireless
        cable 1862 Aerox 5 Wireless
        cable 185A Aerox 9 Wireless
        cable 1876 Aerox 9 Wireless
        cable 1842 Prime Wireless
        cable 184A Prime Mini Wireless
""").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(l => l.Split(' ', 3)).ToDictionary(p => Convert.ToInt32(p[1], 16), p => (p[0], p[2]));

    public static bool IsChannel(HidInfo i) => i.Vendor == Vendor && i.UsagePage >= 0xFF00 && i.OutLength > 1 && i.InLength > 2 && Models.ContainsKey(i.Product);

    private SteelSeriesDevice(HidPort p, HidInfo i) : base(p) { Product = i.Product; (_how, string n) = Models[i.Product]; Name = "SteelSeries " + n; Kind = _how is "aire" or "cable" ? DeviceKind.Raton : DeviceKind.Auriculares; Lights = Kind == DeviceKind.Raton ? LightKind.Whole : LightKind.None; _zones = n.StartsWith("Aerox") ? 3 : 1; }
    private readonly int _zones; private int _rest = -1; private long _painted;
    public static SteelSeriesDevice? Try(HidPort p, HidInfo i) { var d = new SteelSeriesDevice(p, i); return d.Battery() is null ? null : d; }

    /// <summary>The colour of one of its lights. It forgets it when switched off: storing is another message.</summary>
    internal static byte[] Colour(string how, int zone, int c) => new byte[] { 0, (byte)(how == "aire" ? 0x61 : 0x21), 1, (byte)zone, (byte)(c >> 16), (byte)(c >> 8), (byte)c };
    public override bool Paint(Func<int, int?> key, int rest)
    {
        long now = Environment.TickCount64; if (rest == _rest && now - _painted < 10000 || now - _painted < 120) return true; bool ok = true;
        for (int z = 0; z < _zones; z++) ok &= Port.Send(Colour(_how, z, rest)); if (ok) { _rest = rest; _painted = now; } return ok;
    }
    /// <summary>Its own rainbow, which is how it comes from the shop.</summary>
    public override void ReleaseLights() { Port.Send(new byte[] { 0, (byte)(_how == "aire" ? 0x62 : 0x22), 0xFF }); _rest = -1; }

    internal static byte[] Question(string how) => how switch
    { "siete" => new byte[] { 6, 0x18 }, "uno" => new byte[] { 6, 0x12 }, "pro" => new byte[] { 6, 0xB0 }, "aire" => new byte[] { 0, 0xD2 }, "cable" => new byte[] { 0, 0x92 }, _ => new byte[] { 0, 0xB0 } };

    public override (int Percent, bool Charging)? Battery() { var q = Question(_how); return Port.Ask(q, a => a.Length > 2 && a[0] == q[0] && a[1] == q[1], 500) is { } a ? Read(_how, a) : null; }

    /// <summary>Windows puts the report's number first, so what those projects call 2 may be 3 here.</summary>
    internal static (int, bool)? Read(string how, byte[] a)
    {
        int At(int i) => i < a.Length ? a[i] : 0; (int, bool)? Is(int pct, bool charging) => pct is >= 0 and <= 100 ? (pct, charging) : null;
        return how switch
        {
            "siete" => Is(At(2), false),
            "uno" => At(2) == 1 ? null : Is(At(3), false),
            "mas" => At(2) == 1 ? null : Is(Math.Min(At(3), 4) * 25, At(4) == 1),
            "nova" => At(4) == 0 ? null : Is(Math.Min(At(3), 4) * 25, At(4) is 1 or 2),
            "nova%" => At(4) == 0 ? null : Is(Math.Min(At(3), 100), At(4) is 1 or 2),
            "cinco" => At(2) == 2 ? null : Is(Math.Min(At(4), 100), At(5) == 1),
            "pro" => At(15) == 1 ? null : Is(Math.Min(At(6), 8) * 100 / 8, At(15) == 2),
            _ => (At(2) & 0x7F) == 0 ? null : Is(((At(2) & 0x7F) - 1) * 5, (At(2) & 0x80) != 0),
        };
    }
}
