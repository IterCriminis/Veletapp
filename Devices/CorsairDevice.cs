using System;
using System.Collections.Generic;
using System.Linq;

namespace Veletapp.Devices;

/// <summary>Any recent Corsair mouse, keyboard or headset, through a receiver or its cable. Everything
/// is a numbered property that is read or written; writing needs the device in software mode.</summary>
internal sealed class CorsairDevice : Peripheral
{
    public const int Vendor = 0x1B1C;
    private const byte Get = 2, Set = 1;
    private const byte Hz = 0x01, Light = 0x02, Mode = 0x03, SleepOn = 0x0D, SleepTime = 0x0E, Level = 0x0F, Charge = 0x10, Model = 0x12, DpiAll = 0x20, DpiX = 0x21, DpiY = 0x22, SideOn = 0x46, SideLevel = 0x47;

    private readonly byte _target; private readonly int _id, _out; private int _leds; private bool _typed; private byte _handle; private bool _software; private int _wait = 400;
    public override string Maker => "Corsair";

    private CorsairDevice(HidPort p, HidInfo i, byte target) : base(p) { _target = target; _out = i.OutLength; _id = i.OutLength == 64 ? 2 : 0; }

    /// <summary>Mice, keyboards and headsets; coolers and hubs share the page but not the numbers.</summary>
    public static bool IsChannel(HidInfo i) => i.Vendor == Vendor && i.UsagePage == 0xFF42 && i.Usage == 1 && i.OutLength >= 33 && (i.Product >> 8) is 0x0A or 0x1B or 0x2A or 0x2B;
    public static byte[] Targets(HidInfo i) => IsReceiver(i) ? new byte[] { 9, 10, 11 } : (i.Product >> 8) is 0x0A or 0x2A ? new byte[] { 9, 8 } : new byte[] { 8 };
    private static bool IsReceiver(HidInfo i) => i.Product is 0x1B65 or 0x1B7F or 0x1B81 or 0x1BA6 or 0x1BDC or 0x2B00 or 0x2B07 or 0x2B1B or 0x2B42 || i.Name.Contains("receiver", StringComparison.OrdinalIgnoreCase) || i.Name.Contains("dongle", StringComparison.OrdinalIgnoreCase);

    public static CorsairDevice? Try(HidPort p, HidInfo i, byte target, Action<string> log)
    {
        var d = new CorsairDevice(p, i, target) { _wait = 250 };
        int? model = d.Read(Model), level = d.Read(Level); d._wait = 400;
        // The radio loses an answer now and then, and the model decides the name.
        for (int again = 0; again < 3 && model is null && level is not null; again++) model = d.Read(Model);
        var raw = level is null ? null : d.Battery(); log($"[Corsair] {i.Product:X4} destino {target}: modelo {(model is int m ? (m & 0xFFFF).ToString("X4") : "no contesta")}, batería {(raw is { } b ? b.Percent + " %" : "sin dato")}");
        d._battery = raw is not null;
        int pid = model is int n && (n >> 16 & 0xFFFF) is not 0 and not Vendor ? n >> 16 & 0xFFFF : (model ?? 0) & 0xFFFF;
        var known = CorsairModels.Find(pid) ?? (target == 8 ? CorsairModels.Find(i.Product) : null);
        bool headset = (i.Product >> 8) is 0x0A or 0x2A;
        if (model is null && level is null || headset && raw is null || known is null && raw is null && target != 8) return null;
        d.Name = known is { } kn ? "Corsair " + kn.Name : Clean(i.Name); string how = known?.How ?? (headset ? "H3" : ""); int count = how.Length > 1 && int.TryParse(how[(how[0] == 'T' ? 2 : 1)..], out int c) ? c : 0;
        d.Kind = headset ? DeviceKind.Auriculares : how.StartsWith('M') || known is null && i.Name.Contains("mouse", StringComparison.OrdinalIgnoreCase) ? DeviceKind.Raton : DeviceKind.Teclado;
        if (how.StartsWith('T')) { d._typed = true; d._handle = (byte)(how[1] - '0'); d._leds = (count - 2) / 3; }
        else if (how.StartsWith('P')) d._leds = count / 3; else d._leds = count;
        // Keyboards on the air use another way of drawing.
        d.Lights = d._leds == 0 || d.Kind == DeviceKind.Teclado && target != 8 ? LightKind.None : d.Kind == DeviceKind.Teclado && d._leds > 60 ? LightKind.Keys : LightKind.Whole;
        log($"[Corsair] {d.Name} ({d.Kind}, {i.Product:X4}, destino {target}, luces {d.Lights} {d._leds})");
        return d;
    }

    private static string Clean(string s)
    {
        foreach (string cut in new[] { "CORSAIR", "Gaming Receiver", "USB Gaming Headset", "Gaming Headset", "Gaming Dongle", "Gaming Keyboard", "Mechanical", "Gaming Mouse", "USB Receiver", "Receiver" }) s = s.Replace(cut, "", StringComparison.OrdinalIgnoreCase);
        s = s.Trim(); return s.Length > 0 ? "Corsair " + s : "Corsair";
    }

    private byte[] Question(byte command, byte property, int value = 0)
    {
        var r = new byte[_out]; r[0] = (byte)_id; r[1] = _target; r[2] = command; r[3] = property;
        BitConverter.GetBytes(value).CopyTo(r, 5);
        return r;
    }

    private byte[]? Ask(byte[] r) => Port.Ask(r, a => a.Length >= 8 && a[1] == _target - 8 && a[2] == r[2], _wait);
    private int? Read(byte property) => Ask(Question(Get, property)) is { } a && a[3] == 0 ? BitConverter.ToInt32(a, 4) : null;
    private bool Write(byte property, int value) => Ask(Question(Set, property, value)) is { } a && a[3] == 0;

    public override string? Version() => Ask(Question(Get, 0x13)) is { } a && a[3] == 0 && a[4] + a[5] + a[6] > 0 ? $"{a[4]}.{a[5]}.{a[6] | a[7] << 8}" : null;
    private bool _battery;
    public override bool HasBattery => _battery;
    public override bool Alive() => Read(Model) is not null || Read(Level) is not null;
    public override (int Percent, bool Charging)? Battery() => Read(Level) is int v and > 0 and <= 1000 ? ((v + 5) / 10, Read(Charge) == 1) : null;      // 0 means it hasn't measured it yet

    /// <summary>In software mode what the PC says wins; otherwise the device goes back to what it has stored.</summary>
    private bool Software(bool on) { if (!Write(Mode, on ? 2 : 1)) return false; _software = on; _open = _open && on; return true; }
    private bool Change(Func<bool> writes)
    {
        bool was = _software; if (!was && !Software(true)) return false;
        try { return writes(); } finally { if (!was) Software(false); }
    }

    // ---- mouse -------------------------------------------------------------------------------

    private bool _managed;
    public override bool HasDpi => Kind == DeviceKind.Raton; public override int MaxDpi => 26000;
    public override bool TakeControl(bool take) { if (Kind != DeviceKind.Raton) return true; _managed = take; return take ? _software || Software(true) : _painting || !_software || Software(false); }
    public override int? Dpi() => HasDpi ? (Read(DpiX) ?? Read(DpiAll)) is int v and > 0 ? v & 0xFFFF : null : null;
    public override bool SetDpi(int dpi, int liftOff = -1) => (Write(DpiX, dpi) & Write(DpiY, dpi)) || Write(DpiAll, dpi);
    public override bool HasRate => Kind == DeviceKind.Raton;
    public override int? Rate() => Read(Hz) is int v and >= 1 and <= 7 ? 125 << v - 1 : null;
    public override int[] Rates() => Enumerable.Range(0, Rate() is > 1000 ? 7 : 4).Select(i => 125 << i).ToArray();
    /// <summary>The device disconnects and comes back when this changes.</summary>
    public override bool SetRate(int hz) { int step = 1; while (125 << step - 1 < hz && step < 7) step++; return Rate() is int now && (now == 125 << step - 1 || Write(Hz, step)); }

    // ---- headset -----------------------------------------------------------------------------

    /// <summary>How much of your own voice you hear, 0-100.</summary>
    public override bool SetSidetone(int pct) => Change(() => Write(SideOn, pct > 0 ? 1 : 0) && (pct <= 0 || Write(SideLevel, Math.Clamp(pct, 0, 100) * 10)));
    public override int? Sidetone() => Kind != DeviceKind.Auriculares ? null : Read(SideOn) is int on ? (on == 0 ? 0 : Read(SideLevel) / 10) : null;
    /// <summary>Brightness of the lights, 0-100. The device keeps its own effect.</summary>
    public override bool SetLight(int pct) => Change(() => Write(Light, Math.Clamp(pct, 0, 100) * 10));
    public override int? LightLevel() => Read(Light) is int v and >= 0 and <= 1000 ? v / 10 : null;
    /// <summary>Minutes without use before it switches off; 0 = never.</summary>
    public override bool SetSleep(int minutes) => Change(() => Write(SleepOn, minutes > 0 ? 1 : 0) && (minutes <= 0 || Write(SleepTime, Math.Min(minutes, 90) * 60000)));
    public override int? Sleep() => !_battery ? null : Read(SleepOn) is int on ? (on == 0 ? 0 : Read(SleepTime) / 60000) : null;

    // ---- lights: only while the PC is in charge ------------------------------------------------

    private bool _painting, _open;

    /// <summary>Where a key's light is: by its standard number, with the modifiers moved after the rest.</summary>
    internal static int LedOf(int usage) => usage >= 0xE0 ? usage - 0xE0 + 105 : usage;

    public override bool Paint(Func<int, int?> key, int rest)
    {
        _painting = true; if (!_software && !Software(true)) return false;
        if (!_open)
        {
            var o = new byte[_out]; o[0] = (byte)_id; o[1] = _target; o[2] = 0x0D; o[3] = _handle; o[4] = _typed ? (byte)0x22 : (byte)1;
            if (Ask(o) is null) return false; _open = true;                                             // it also says no when it was open already
        }
        var data = Picture(_leds, _typed, Lights == LightKind.Keys, Name.Contains("K60") || Name.Contains("K95") ? 4 : 0, Kind == DeviceKind.Auriculares, key, rest);
        // Length first, then as many messages as it takes.
        int room = _out - 4, at = 0; bool first = true;
        while (first || at < data.Length)
        {
            var r = new byte[_out]; r[0] = (byte)_id; r[1] = _target; r[2] = first ? (byte)6 : (byte)7; r[3] = _handle; int head = 4;
            if (first) { BitConverter.GetBytes(data.Length).CopyTo(r, 4); head = 8; }
            int n = Math.Min(data.Length - at, room - (head - 4)); Array.Copy(data, at, r, head, n); at += n; first = false;
            if (Ask(r) is not { } a || a[3] != 0) { _open = false; return false; }
        }
        return true;
    }

    internal static byte[] Picture(int leds, bool typed, bool keys, int shift, bool headset, Func<int, int?> key, int rest)
    {
        var c = new int[leds]; Array.Fill(c, rest); if (headset && leds == 3) c[2] = 0;                   // the microphone's shows whether it is muted
        if (keys) foreach (int u in Usages) { int i = LedOf(u) - shift; if (i >= 0 && i < leds && key(u) is int v) c[i] = v; }
        var d = new byte[(typed ? 2 : 0) + leds * 3]; if (typed) d[0] = 0x12;
        for (int i = 0; i < leds; i++)
            if (typed) { d[2 + 3 * i] = (byte)(c[i] >> 16); d[3 + 3 * i] = (byte)(c[i] >> 8); d[4 + 3 * i] = (byte)c[i]; }
            else { d[i] = (byte)(c[i] >> 16); d[leds + i] = (byte)(c[i] >> 8); d[2 * leds + i] = (byte)c[i]; }
        return d;
    }

    public override void ReleaseLights() { if (!_painting) return; _painting = false; if (!_managed && _software) Software(false); else _open = false; }
    public override void Dispose() { if (!Gone && _software) Software(false); }
}
