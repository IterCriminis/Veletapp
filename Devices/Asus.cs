using System;
using System.Collections.Generic;
using System.Linq;
using Veletapp.Keyboard;

namespace Veletapp.Devices;

/// <summary>ASUS ROG and TUF mice and keyboards. They take 64-byte messages: 12 asks, 51 changes and C0
/// paints. What each one means comes from G-Helper and OpenRGB (GPL). Written from their sources, never
/// tried on a real one. Nothing is ever saved inside: switching them off brings back what they had.</summary>
internal abstract class AsusDevice : Peripheral
{
    public const int Vendor = 0x0B05, Omni = 0x1ACE;
    public override string Maker => "ASUS"; public int Product { get; } protected readonly byte Id0;
    protected AsusDevice(HidPort p, HidInfo i) : base(p) { Product = i.Product; Id0 = Number(i.Path); }

    /// <summary>Which report they talk through. Only those of the wireless receivers have a number.</summary>
    internal static byte Number(string path) => path.Contains("&col03", StringComparison.OrdinalIgnoreCase) ? (byte)3 : path.Contains("&col02", StringComparison.OrdinalIgnoreCase) && path.Contains("mi_02", StringComparison.OrdinalIgnoreCase) ? (byte)2 : (byte)0;
    protected static bool Channel(HidInfo i, string place) => i.Vendor == Vendor && i.UsagePage >= 0xFF00 && i.OutLength >= 64 && (place == "-" || i.Path.Contains(place, StringComparison.OrdinalIgnoreCase));

    /// <summary>FF AA means it doesn't know how; an empty answer, that what is behind the receiver sleeps.</summary>
    internal static bool Answers(byte[] q, byte[] a) => a.Length > 5 && a[0] == q[0] && (a[1] == q[1] && a[2] == q[2] && (q[1] != 0x12 || q[2] != 4 || a[3] == q[3]) || Refused(a));
    private static bool Refused(byte[] a) => a[1] == 0xFF && a[2] == 0xAA || a[1] == 0 && a[2] == 0 && a[3] == 0;
    protected static byte[]? Exchange(HidPort p, params byte[] q) => p.Ask(q, a => Answers(q, a), 350) is { } r && !Refused(r) ? r : null;
    protected byte[]? Ask(params byte[] rest) => Exchange(Port, rest.Prepend(Id0).ToArray());
    protected bool Send(params byte[] rest) => Port.Send(rest.Prepend(Id0).ToArray());

    /// <summary>The receiver says who is behind it: two bytes each, every four.</summary>
    public static int[] Behind(HidPort receiver) => receiver.Ask(new byte[] { 1, 0xA0, 0, 0 }, a => a.Length > 8 && a[0] == 1, 500) is { } a ? Paired(a) : Array.Empty<int>();
    internal static int[] Paired(byte[] a) => Enumerable.Range(0, (a.Length - 5) / 4).Select(n => a[5 + n * 4] | a[6 + n * 4] << 8).TakeWhile(n => n != 0).ToArray();
    /// <summary>The same receiver shows several channels: this part of the address is shared by them all.</summary>
    internal static string Unit(string path) { var p = path.Split('#'); if (p.Length < 3) return path; int cut = p[2].LastIndexOf('&'); return cut > 0 ? p[2][..cut] : p[2]; }

    protected static IEnumerable<string[]> Rows(string table, int parts) => table.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(l => l.Split(' ', parts));
}

internal sealed class AsusMouse : AsusDevice
{
    /// <summary>x sideways sensitivity too, c a colour for each one, b battery, q told in quarters, t faster with
    /// some receivers, g all lights in one answer, v four levels of light, 2 the older order, k Strix Carry, h counts from 0.</summary>
    internal sealed record Model(string Place, int Slots, int MaxDpi, int Step, int From, int To, string Zones, string Has, string Name) { public bool Is(char c) => Has.Contains(c); }
    internal static readonly Dictionary<string, Model> Models = Rows(AsusModels.Mice, 9).ToDictionary(p => p[0], p => new Model(p[1], int.Parse(p[2]), int.Parse(p[3]), int.Parse(p[4]), p[5][0] - '0', p[5][1] - '0', p[6] == "-" ? "" : p[6], p[7], p[8]));
    internal static readonly int[] Hz = { 125, 250, 500, 1000, 2000, 4000, 8000 };

    private readonly Model _m; private readonly bool _boost; private int _asked, _shown = -1, _count; private long _last; private List<byte[]>? _before;

    /// <summary>The name in the table; behind a receiver, that of what it is paired with.</summary>
    internal static string? Key(HidInfo i, int[] behind) => i.Product == AsusDevice.Omni ? behind.Select(n => $"{n:X4}*").FirstOrDefault(Models.ContainsKey)
        : i.Product == 0x1AD0 && i.Name.Contains("EXTREME", StringComparison.OrdinalIgnoreCase) ? "1AD0+" : Models.ContainsKey($"{i.Product:X4}") ? $"{i.Product:X4}" : null;
    public static bool IsChannel(HidInfo i, int[] behind) => Key(i, behind) is { } k && Channel(i, Models[k].Place);

    private AsusMouse(HidPort p, HidInfo i, Model m) : base(p, i)
    {
        _m = m; Name = "ASUS " + m.Name; Kind = DeviceKind.Raton; Lights = m.Zones == "" ? LightKind.None : LightKind.Whole;
        _boost = m.Is('t') && i.Product == Omni && Ask(0x7D, 0x20, 2) is { } a && a[5] == 1;
    }
    public static AsusMouse? Try(HidPort p, HidInfo i, int[] behind, Action<string> say)
    {
        var m = Models[Key(i, behind)!]; if (Exchange(p, Number(i.Path), 0x12, 0) is not { } a || m.Is('b') && Exchange(p, Number(i.Path), 0x12, 7) is null) return null;
        say($"[ASUS] {i.Product:X4} {m.Name}: {Convert.ToHexString(a, 0, 20)}"); var d = new AsusMouse(p, i, m); return d.HasBattery && d.Battery() is null ? null : d;
    }

    public override bool Alive() => !Gone && Ask(0x12, 0) is not null;
    public override bool HasBattery => _m.Is('b');
    public override (int Percent, bool Charging)? Battery() => Ask(0x12, 7) is { } a ? Battery(_m, a) : null;
    /// <summary>Nothing left and not charging is how a sleeping one looks.</summary>
    internal static (int, bool)? Battery(Model m, byte[] a) { int v = a[m.Is('k') ? 7 : 5] * (m.Is('q') ? 25 : 1); bool c = a.Length > 10 && a[10] > 0; return v is <= 0 or > 100 && !c ? null : (Math.Clamp(v, 0, 100), c); }

    // ---- sensitivity and rate ------------------------------------------------------------------

    public override bool HasDpi => true; public override int MaxDpi => _m.MaxDpi;
    /// <summary>It keeps several sensitivities: the one in use is the one that is read and changed.</summary>
    private int? Slot() => Ask(0x12, 0) is { } a ? Slot(_m, a) : null;
    internal static int Slot(Model m, byte[] a) => Math.Clamp(a[m.Is('k') ? 11 : 12] - (m.Is('h') ? 0 : 1), 0, m.Slots - 1);
    internal static int ReadDpi(Model m, byte[] a, int slot) { int at = 5 + slot * (m.Is('x') ? 4 : 2); return ((a[at + 1] << 8 | a[at]) + 1) * m.Step; }
    internal static int Round(Model m, int dpi) => Math.Clamp((dpi + m.Step / 2) / m.Step, 1, m.MaxDpi / m.Step) * m.Step;
    internal static byte[] DpiMessage(Model m, int slot, int dpi, byte[]? colours)
    {
        int v = Round(m, dpi) / m.Step - 1; var q = new List<byte> { 0x51, 0x31, (byte)slot, 0, (byte)v, (byte)(v >> 8) };
        if (m.Is('c') && colours is not null) q.AddRange(colours.Skip(5 + slot * 3).Take(3)); return q.ToArray();
    }

    public override int? Dpi()
    {
        if (Slot() is not int s || Ask(0x12, 4, (byte)(_m.Is('x') ? 2 : 0)) is not { } a) return null;
        int is_ = ReadDpi(_m, a, s); return _asked > 0 && Round(_m, _asked) == is_ ? _asked : is_;      // it goes in steps: the nearest is what was asked for
    }
    public override bool SetDpi(int dpi, int liftOff = -1)
    {
        _asked = dpi = Math.Clamp(dpi, 100, MaxDpi); if (Slot() is not int s) return false; if (Dpi() == dpi) return true;
        // Without its colour the light of that sensitivity would go out.
        var c = _m.Is('c') ? Ask(0x12, 4, 3) : null; if (_m.Is('c') && c is null) return false;
        return Ask(DpiMessage(_m, s, dpi, c)) is not null;
    }

    public override bool HasRate => true;
    public override int[] Rates() => Hz[_m.From..((_boost ? 6 : _m.To) + 1)];
    internal static int? ReadRate(Model m, byte[] a, bool boost) { int raw = a[m.Is('2') ? 9 : 13], v = boost && raw >> 4 > 0 ? raw >> 4 : raw & 7; return v < Hz.Length ? Hz[v] : null; }
    public override int? Rate() => Ask(0x12, 4, 0) is { } a ? ReadRate(_m, a, _boost) : null;
    public override bool SetRate(int hz) => Rates().Contains(hz) && Ask(0x51, 0x31, (byte)(_m.Is('2') ? 2 : 4), 0, (byte)Array.IndexOf(Hz, hz)) is not null;

    // ---- lights --------------------------------------------------------------------------------

    private byte All => Product == 0x1847 ? (byte)0 : (byte)3;
    /// <summary>What was on: effect, brightness, colour, direction, random and speed of each place.</summary>
    private List<byte[]> Now()
    {
        var l = new List<byte[]>(); byte[]? one = _m.Is('g') ? Ask(0x12, 3, 0) : null;
        for (int n = 0; n < _m.Zones.Length; n++)
        {
            int z = _m.Zones[n] - '0'; if ((_m.Is('g') ? one : Ask(0x12, 3, (byte)n)) is not { } a) continue; int at = _m.Is('g') ? 5 + z * 5 : 5, more = _m.Is('g') ? 21 : 11;
            l.Add(new byte[] { 0x51, 0x28, (byte)z, 0, a[at], a[at + 1], a[at + 2], a[at + 3], a[at + 4], a[more], a[more + 1], a[more + 2] });
        }
        return l;
    }
    public override bool Paint(Func<int, int?> key, int rest)
    {
        long now = Environment.TickCount64; if (rest == _shown && now - _last < 10000 || now - _last < 90) return true;          // the radio isn't there for this
        _before ??= Now(); _last = now; _shown = rest;
        var q = new byte[] { 0x51, 0x28, All, 0, 0, (byte)(_m.Is('v') ? 4 : 100), (byte)(rest >> 16), (byte)(rest >> 8), (byte)rest, 0, 0, 0 };
        return _count++ % 40 == 0 ? Ask(q) is not null : Send(q);
    }
    public override void ReleaseLights() { foreach (var q in _before ?? new()) Ask(q); _before = null; _shown = -1; }
}

internal sealed class AsusKeyboard : AsusDevice
{
    internal sealed record Model(string Place, int Battery, string Lights, string Name);
    internal static readonly Dictionary<string, Model> Models = Rows(AsusModels.Keyboards, 5).ToDictionary(p => p[0], p => new Model(p[1], int.Parse(p[2]), p[3], p[4]));
    /// <summary>Number of each light and its key, on American boards and on European ones.</summary>
    internal static readonly Dictionary<string, (byte Led, byte Key)[][]> Maps = Rows(AsusModels.Lights, 3).ToDictionary(p => p[0], p => p.Skip(1).Select(h => Convert.FromHexString(h).Chunk(2).Select(c => (c[0], c[1])).ToArray()).ToArray());
    private static readonly int[] European = { 3, 4, 5, 7, 8, 11, 12, 15, 18, 19, 20, 23, 25 };

    private readonly Model _m; private readonly (byte Led, byte Key)[] _map = Array.Empty<(byte, byte)>(); private int[]? _shown; private int _count, _profile = -1, _quiet; private long _last; private readonly bool _deaf; private bool _told;

    internal static string? Key(HidInfo i, int[] behind) => i.Product == AsusDevice.Omni ? behind.Select(n => $"{n:X4}*").FirstOrDefault(Models.ContainsKey) : Models.ContainsKey($"{i.Product:X4}") ? $"{i.Product:X4}" : null;
    public static bool IsChannel(HidInfo i, int[] behind) => Key(i, behind) is { } k && Channel(i, Models[k].Place);

    private AsusKeyboard(HidPort p, HidInfo i, Model m, bool deaf) : base(p, i)
    {
        _m = m; _deaf = deaf; Name = "ASUS " + m.Name; Kind = DeviceKind.Teclado; Lights = m.Lights == "-" ? LightKind.Whole : LightKind.Keys;
        if (Lights == LightKind.Keys) _map = Maps[m.Lights][Ask(0x12, 0x12) is { } a && European.Contains(a[6]) ? 1 : 0];
    }
    public static AsusKeyboard? Try(HidPort p, HidInfo i, int[] behind, Action<string> say)
    {
        var m = Models[Key(i, behind)!]; var a = Exchange(p, Number(i.Path), 0x12, 0) ?? Exchange(p, Number(i.Path), 0x12, 0);
        if (a is null ? !Trusted(i, m) : a[5] == 0xFA) { say($"[ASUS] {i.Product:X4} {m.Name}: no contesta"); return null; }
        say($"[ASUS] {i.Product:X4} {m.Name}: {(a is null ? "no contesta, lo intento igual" : Convert.ToHexString(a, 0, 20))}"); var d = new AsusKeyboard(p, i, m, a is null); return d.HasBattery && d.Battery() is null ? null : d;
    }

    /// <summary>On a cable and with a channel we are sure of, it is there even if it says nothing. G-Helper does the same.</summary>
    internal static bool Trusted(HidInfo i, Model m) => m.Battery == 0 && m.Place != "-" && i.Product != Omni;

    public override bool Alive() => !Gone && (_deaf || Ask(0x12, 0) is not null);
    public override bool HasBattery => _m.Battery > 0;
    public override (int Percent, bool Charging)? Battery() => Ask(0x12, 1) is { } a && a[_m.Battery] is var v && (v is > 0 and <= 100 || a[9] == 1) ? (Math.Min((int)v, 100), a[9] == 1) : null;

    /// <summary>Fourteen lights fit in each message.</summary>
    internal static List<byte[]> Messages(IEnumerable<(byte Led, int Colour)> lights) => lights.Chunk(14)
        .Select(c => new byte[] { 0xC0, 0x81, (byte)c.Length, 0 }.Concat(c.SelectMany(l => new[] { l.Led, (byte)(l.Colour >> 16), (byte)(l.Colour >> 8), (byte)l.Colour })).ToArray()).ToList();

    /// <summary>One message at a time: the next waits for the keyboard to take this one, or it loses some.
    /// One that never says anything is just sent everything.</summary>
    private bool Tell(byte[] what)
    {
        var q = what.Prepend(Id0).ToArray(); if (_quiet >= 16) return Port.Send(q);
        var a = Port.Ask(q, x => Answers(q, x), 40); bool no = a is not null && a[1] == 0xFF && a[2] == 0xAA; _quiet = a is null ? _quiet + 1 : 0;
        if (!_told) { _told = true; Core.Log.Write($"[ASUS] {Name}, colores: {(a is null ? "no contesta" : no ? "los rechaza" : "los acepta")}"); }
        return !no && !Gone;
    }

    public override bool Paint(Func<int, int?> key, int rest)
    {
        long now = Environment.TickCount64; if (now - _last < 60) return true;
        // The profile in use is what brings its own effect back afterwards.
        if (_profile < 0) _profile = Ask(0x12, 0) is { } a && a.Length > 11 && a[11] is > 0 and <= 6 ? a[11] % 6 : 99;
        bool check = _count++ % 40 == 0; if (check) _shown = null; _last = now;
        if (Lights == LightKind.Whole)
        {
            if (_shown is not null && _shown[0] == rest) return true; _shown = new[] { rest };
            var q = new byte[] { 0x51, 0x2C, 0, 0, 1, 100, 0, 0, (byte)(rest >> 16), (byte)(rest >> 8), (byte)rest }; return Tell(q);
        }
        var want = _map.Select(l => (l.Key > 0 ? key(l.Key) : null) ?? rest).ToArray(); var old = _shown; _shown = want; bool ok = true;
        foreach (var q in Messages(_map.Select((l, n) => (l.Led, n)).Where(x => old is null || old[x.n] != want[x.n]).Select(x => (x.Led, want[x.n])))) ok &= Tell(q);
        return ok;
    }
    public override void ReleaseLights() { if (_profile is >= 0 and < 6) Ask(0x51, 0, 0, 0, (byte)_profile); _profile = -1; _shown = null; _count = _quiet = 0; }
}
