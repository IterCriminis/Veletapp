using System;
using System.Collections.Generic;
using System.Linq;
using Veletapp.Keyboard;

namespace Veletapp.Devices;

internal enum LightKind { None, /* only a fixed colour */ Fixed, /* one colour that can move */ Whole, Keys }

/// <summary>A mouse, keyboard or headset that Veletapp speaks to directly. What a model can't do
/// answers null or false. Used from the hub's thread; <see cref="Paint"/> also from the lights'.</summary>
internal abstract class Peripheral : IDisposable
{
    protected readonly HidPort Port;
    protected Peripheral(HidPort p) => Port = p;
    public string Name { get; protected set; } = ""; public DeviceKind Kind { get; protected set; } = DeviceKind.Otro;
    public abstract string Maker { get; }
    /// <summary>The same from one day to the next, so its settings are found again.</summary>
    public string Id { get; set; } = "";
    public bool Gone => Port.Closed; public int Misses;

    /// <summary>The version of its own program, as its maker writes it.</summary>
    public virtual string? Version() => null;
    public virtual (int Percent, bool Charging)? Battery() => null;
    /// <summary>Whether it is there, for those on a cable or without a battery figure.</summary>
    public virtual bool Alive() => !Gone;
    public virtual bool HasBattery => false;

    public virtual bool HasDpi => false; public virtual int MaxDpi => 8000;
    public virtual int? Dpi() => null; public virtual bool SetDpi(int dpi, int liftOff = -1) => false; public virtual int? LiftOff() => null;
    public virtual bool HasRate => false; public virtual int? Rate() => null; public virtual int[] Rates() => Array.Empty<int>(); public virtual bool SetRate(int hz) => false;
    /// <summary>Settings kept inside win until it is told that the PC is in charge.</summary>
    public virtual bool TakeControl(bool take) => true;

    public virtual int? Sidetone() => null; public virtual bool SetSidetone(int pct) => false;
    public virtual int? Sleep() => null; public virtual bool SetSleep(int minutes) => false;
    public virtual int? LightLevel() => null; public virtual bool SetLight(int pct) => false;

    public LightKind Lights { get; protected set; }
    /// <summary>Shows a picture: a colour for each key, by its number in the keyboard standard, and one for everything else.</summary>
    public virtual bool Paint(Func<int, int?> key, int rest) => false;
    /// <summary>Gives the lights back to the device's own effect.</summary>
    public virtual void ReleaseLights() { }
    /// <summary>Its lights can't be led, only told once what to do; it remembers.</summary>
    public virtual bool Keeps => false;
    public virtual bool Keep(string want) => false;
    /// <summary>Which of the equalizers it has inside is in use, from 1.</summary>
    public virtual int? Preset() => null; public virtual bool SetPreset(int n) => false;

    public virtual void Dispose() { }

    private static readonly Dictionary<int, int> LedOf = KeyMap.Main.Concat(KeyMap.Pad).Where(k => k.Usage > 0 && k.Led >= 0).ToDictionary(k => k.Usage, k => k.Led);
    static Peripheral() { if (LedOf.TryGetValue(0x32, out int led)) LedOf.TryAdd(0x31, led); }          // the same key on boards from the US
    /// <summary>Turns the Everest's picture into one any keyboard can follow, key by key.</summary>
    public static Func<int, int?> KeysOf(int[] frame, int brightness) => usage => LedOf.TryGetValue(usage, out int led) ? Dim(frame[led], brightness) : null;
    public static int Dim(int c, int pct) => ((c >> 16 & 255) * pct / 100) << 16 | ((c >> 8 & 255) * pct / 100) << 8 | (c & 255) * pct / 100;
    public static int Average(int[] band)
    {
        if (band.Length == 0) return 0; long r = 0, g = 0, b = 0; foreach (int c in band) { r += c >> 16 & 255; g += c >> 8 & 255; b += c & 255; }
        return (int)(r / band.Length) << 16 | (int)(g / band.Length) << 8 | (int)(b / band.Length);
    }
    /// <summary>Every key number a normal keyboard may have.</summary>
    protected static readonly int[] Usages = Enumerable.Range(4, 0x65 - 4 + 1).Concat(Enumerable.Range(0xE0, 8)).ToArray();
}
