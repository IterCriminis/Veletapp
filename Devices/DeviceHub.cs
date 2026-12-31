using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Veletapp.Core;

namespace Veletapp.Devices;

internal enum DeviceKind { Raton, Auriculares, Mando, Teclado, Altavoz, Movil, Otro }

/// <summary>What is known about a battery-powered device. Offline keeps the last charge seen.</summary>
internal sealed record DeviceState(DeviceKind Kind, string Name, int Percent, bool Charging, bool Online)
{
    /// <summary>Tells devices apart. The mouse and headset we look after are "Raton" and "Auriculares".</summary>
    public string Id { get; init; } = Kind.ToString();
    /// <summary>It only says low, medium or full.</summary>
    public bool Rough { get; init; }
    public string Short => Percent < 0 ? "sin dato" : Rough ? Percent switch { <= 10 => "vacía", <= 25 => "baja", <= 75 => "media", _ => "llena" } : Percent + " %";
    public string Text => !Online ? $"{Name}: apagado o en reposo (último dato: {Short})" : $"{Name}: {(Rough ? "batería " : "")}{Short}" + (Charging ? ", cargando" : "");
}

/// <summary>What the window shows of a device.</summary>
internal sealed record Gadget(string Id, string Name, string Maker, DeviceKind Kind, LightKind Lights, bool Main, bool Keeps = false);

/// <summary>Looks after every Logitech and Corsair device on its own thread: finds them, reads their
/// batteries every half minute and applies what the person asks for.</summary>
internal sealed class DeviceHub : IDisposable
{
    private readonly Config _cfg; private readonly Thread _thread; private readonly AutoResetEvent _wake = new(false); private volatile bool _stop;
    private readonly Queue<Action> _jobs = new(); private volatile Peripheral[] _all = Array.Empty<Peripheral>(); private readonly Dictionary<string, (HidPort Port, HidInfo Info)> _ports = new(); private readonly Func<(int[] Frame, int[] Band, int Brightness)> _picture; private readonly Thread _painter;
    /// <summary>The ones the Mouse and Headset pages are about: the first of each that answers.</summary>
    private Peripheral? _mouse => _all.FirstOrDefault(d => d.Kind == DeviceKind.Raton && d.HasDpi);
    private Peripheral? _headset => _all.FirstOrDefault(d => d.Kind == DeviceKind.Auriculares);
    public IReadOnlyList<Gadget> Gadgets => _all.Select(d => new Gadget(d.Id, d.Name, d.Maker, d.Kind, d.Lights, d == _mouse || d == _headset, d.Keeps)).ToArray();
    public Gadget? Mouse => Gadgets.FirstOrDefault(g => g.Main && g.Kind == DeviceKind.Raton); public Gadget? Headset => Gadgets.FirstOrDefault(g => g.Main && g.Kind == DeviceKind.Auriculares);
    /// <summary>A keyboard with a little screen of its own that we can fill, or null.</summary>
    public string? ScreenBoard => _all.OfType<CorsairDevice>().FirstOrDefault(d => d.HasScreen)?.Name;
    public Task<string?> StoreScreen(byte[] points, Action<int> progress) => Task.Run(() => { if (_all.OfType<CorsairDevice>().FirstOrDefault(d => d.HasScreen) is not { } d) return "el teclado no está conectado"; lock (d) return d.StoreScreen(points, progress); });
    public int MaxDpi => _mouse?.MaxDpi ?? 25600;
    public bool CanStore => _mouse is LogitechDevice;
    private volatile DeviceState[] _states = Array.Empty<DeviceState>(); private readonly HashSet<string> _warned = new();
    public OtherBatteries Others { get; }
    public Firmware Firmware { get; }

    public IReadOnlyList<DeviceState> States => _states.Concat(Others?.States ?? Array.Empty<DeviceState>()).ToArray();
    public DeviceState? State(DeviceKind k) => _states.FirstOrDefault(s => s.Id == k.ToString());
    public int? MouseDpi { get; private set; }
    public int? MouseRate { get; private set; }
    public int[] MouseRates { get; private set; } = Array.Empty<int>();
    public int? LiftOff { get; private set; }
    /// <summary>The active profile's own values, 0 = none, and the DPI held by a precision button.</summary>
    public int ProfileDpi { get; private set; }
    public int ProfileRate { get; private set; }
    private int _hold;
    public int WantedDpi => _hold > 0 ? _hold : ProfileDpi > 0 ? ProfileDpi : _cfg.Mouse.Dpi;
    public int WantedRate => _cfg.Mouse.RateFor(ProfileRate, _playing);
    private volatile bool _playing; private bool _seen; private int _turn;
    public int? Sidetone { get; private set; }
    public int? HeadsetPreset { get; private set; }
    public int? HeadsetLight { get; private set; }
    public int? HeadsetSleep { get; private set; }

    /// <summary>Raised on the hub's thread when something above changed.</summary>
    public event Action? Changed;
    /// <summary>A battery fell to the warning level.</summary>
    public event Action<DeviceState>? Low;

    /// <param name="picture">The keyboard's current lights, for those that follow them.</param>
    public DeviceHub(Config cfg, Func<(int[] Frame, int[] Band, int Brightness)> picture)
    {
        _cfg = cfg; _picture = picture; Firmware = new Firmware(cfg); Firmware.Changed += () => { Remembered?.Invoke(); Changed?.Invoke(); }; Others = new OtherBatteries(cfg, () => { foreach (var d in Others?.States ?? Array.Empty<DeviceState>()) Warn(d); Changed?.Invoke(); });
        _thread = new Thread(Run) { IsBackground = true, Name = "Veletapp dispositivos" }; _thread.Start();
        _painter = new Thread(PaintLoop) { IsBackground = true, Name = "Veletapp luces de aparatos" }; _painter.Start();
    }

    private void Run()
    {
        long next = 0;
        while (!_stop)
        {
            try
            {
                while (true) { Action? j; lock (_jobs) if (!_jobs.TryDequeue(out j)) break; j(); }
                if (Environment.TickCount64 >= next) { Poll(); next = Environment.TickCount64 + (_mouse is null || _headset is null ? 15000 : 30000); }
            }
            catch (Exception ex) { Log.Write("[Dispositivos] " + ex); next = Environment.TickCount64 + 15000; }
            _wake.WaitOne((int)Math.Clamp(next - Environment.TickCount64, 50, 30000));
        }
        _painter.Join(1500);
        foreach (var d in _all) lock (d) { if (_cfg.Mouse.Managed && d == _mouse) d.TakeControl(false); d.Dispose(); }
        foreach (var p in _ports.Values) p.Port.Dispose();
    }

    private int _round; private readonly HashSet<string> _settled = new();
    private void Poll()
    {
        var mouse = _mouse; var headset = _headset; _round++;
        foreach (var d in _all)
            lock (d)
            {
                // A headset's radio is also carrying the sound: ask it as little as possible.
                if (d.Kind == DeviceKind.Auriculares && !d.Gone && d.Misses == 0 && _round % 4 != 0) continue;
                var b = d.Gone ? null : d.HasBattery ? d.Battery() : d.Alive() ? (0, false) : ((int, bool)?)null;
                // One lost answer is nothing; several mean it is off, or came back as another device (on its cable).
                if (b is null && (d.Gone || ++d.Misses >= 2)) { Drop(d); continue; }
                if (b is { } v) { d.Misses = 0; if (d.HasBattery) Tell(d, v.Item1, v.Item2); }
            }
        Look();
        if (_mouse is { } m)
            lock (m)
            {
                if (m != mouse)
                {
                    if (m is LogitechDevice l) { Say("[Logitech] todas: " + l.Everything()); Say("[Logitech] frecuencias: " + l.RateFacts()); }
                    // One that only slept still has everything: writing it again would make it stutter.
                    if (!_settled.Add(m.Id) && m.Dpi() == Math.Min(WantedDpi, m.MaxDpi) && (!_cfg.Mouse.Faster || !m.HasRate || m.Rate() == WantedRate)) MouseDpi = m.Dpi(); else { ApplyMouse(); ReadMouse(); if (m is LogitechDevice x) Say("[Logitech] frecuencias después: " + x.RateFacts()); }
                }
                // The mouse forgets our settings when it sleeps for long or is switched off.
                else if (_cfg.Mouse.Managed && m.Dpi() is int d && d != Math.Min(WantedDpi, m.MaxDpi)) { Log.Write($"[Ratón] tenía {d} DPI"); ApplyMouse(); ReadMouse(); }
                // A new rate takes a moment to show, and the mouse may choose another on its cable.
                else if (m.HasRate && m.Rate() is int hz && hz != MouseRate) { Log.Write($"[Ratón] frecuencia: {hz} Hz"); MouseRate = hz; Changed?.Invoke(); }
            }
        if (_headset is { } h && h != headset) lock (h) ReadHeadset();
    }

    /// <summary>Looks for devices in every place where there isn't one yet.</summary>
    private void Look()
    {
        var all = HidPort.List(LogitechDevice.Vendor, CorsairDevice.Vendor, RazerDevice.Vendor, SteelSeriesDevice.Vendor, AsusDevice.Vendor, FractalScape.Vendor); var paths = all.Select(i => i.Path).ToHashSet();
        foreach (var (path, p) in _ports.Where(x => x.Value.Port.Closed || !paths.Contains(x.Key)).ToList()) { p.Port.Dispose(); _ports.Remove(path); _taken.RemoveAll(t => t.Path == path); _behind.Remove(path); }
        foreach (var i in all)
        {
            if (i.UsagePage >= 0xFF00 && i.OutLength > 0) Say($"[Aparatos] canal {i.Vendor:X4}:{i.Product:X4} {i.UsagePage:X4}:{i.Usage:X4} entra {i.InLength} sale {i.OutLength} «{i.Name}»");
            if (LogitechDevice.IsChannel(i)) AskReceiver(i, all);
            if (LogitechDevice.IsChannel(i)) foreach (byte slot in LogitechDevice.Slots(i)) Place(i, slot, p => LogitechDevice.Try(p, i, slot, all.FirstOrDefault(x => x.Vendor == i.Vendor && x.Product == i.Product && x.OutLength == 64 && x.UsagePage == 0xFF43) is { } big ? Open(big) : null, Say));
            else if (CorsairDevice.IsChannel(i)) foreach (byte t in CorsairDevice.Targets(i)) Place(i, t, p => CorsairDevice.Try(p, i, t, Say));
            else if (LogitechHeadset.IsChannel(i)) Place(i, 0, p => LogitechHeadset.Try(p, i, Say));
            else if (CorsairVoid.IsChannel(i)) Place(i, 0, p => { var v = new CorsairVoid(p, i); return v.Battery() is null ? null : v; });
            // The same device may show several channels that would all answer.
            else if (RazerDevice.IsChannel(i)) Place(i, 0, p => _all.Any(d => d is RazerDevice r && r.Product == i.Product) ? null : RazerDevice.Try(p, i, Say));
            else if (SteelSeriesDevice.IsChannel(i)) Place(i, 0, p => _all.Any(d => d is SteelSeriesDevice s && s.Product == i.Product) ? null : SteelSeriesDevice.Try(p, i));
            else if (i.Vendor == AsusDevice.Vendor && Behind(i, all) is var pair && AsusMouse.IsChannel(i, pair)) Place(i, 0, p => _all.Any(d => d is AsusMouse a && a.Product == i.Product) ? null : AsusMouse.Try(p, i, pair, Say));
            else if (i.Vendor == AsusDevice.Vendor && Behind(i, all) is var pair2 && AsusKeyboard.IsChannel(i, pair2)) Place(i, 0, p => _all.Any(d => d is AsusKeyboard a && a.Product == i.Product) ? null : AsusKeyboard.Try(p, i, pair2, Say));
            else if (FractalScape.IsChannel(i)) Place(i, 0, p => _all.Any(d => d is FractalScape) ? null : FractalScape.Try(p, i, Say));
            else if (CorsairOld.IsChannel(i)) Place(i, 0, p => new CorsairOld(p, i));
        }
    }

    private readonly List<(string Path, byte Slot, Peripheral Device)> _taken = new();
    private HidPort? Open(HidInfo i)
    {
        if (_ports.TryGetValue(i.Path, out var has)) return has.Port;
        var p = i.Vendor == RazerDevice.Vendor ? HidPort.OpenSettings(i) : HidPort.Open(i); if (p is null) { Say($"[Aparatos] {i.Vendor:X4}:{i.Product:X4}: no se puede abrir"); return null; }
        _ports[i.Path] = (p, i); return p;
    }

    private void Place(HidInfo i, byte slot, Func<HidPort, Peripheral?> make)
    {
        // A headset found behind its receiver isn't also the receiver itself.
        if (_taken.Any(t => t.Path == i.Path && (t.Slot == slot || i.Vendor == CorsairDevice.Vendor && slot == 8 || t.Slot == 0xFF)) || Open(i) is not { } p) return;
        if (make(p) is not { } d) return;
        string id = d.Name.StartsWith(d.Maker, StringComparison.OrdinalIgnoreCase) ? d.Name : d.Maker + " " + d.Name; int n = 2; d.Id = id; while (_all.Any(x => x.Id == d.Id)) d.Id = $"{id} {n++}";
        _taken.Add((i.Path, slot, d)); _all = _all.Append(d).ToArray();
        if (d.HasBattery && d.Battery() is { } b) Tell(d, b.Percent, b.Charging); Changed?.Invoke();
        if (d.Version() is { } mine) Firmware.Seen(d.Id, d.Name, d.Maker, d.Kind, mine);
    }
    private readonly HashSet<int> _receivers = new();
    private readonly Dictionary<string, int[]> _behind = new();

    /// <summary>What an ASUS Omni receiver is paired with, by their numbers. Its first channel tells.</summary>
    private int[] Behind(HidInfo i, List<HidInfo> all)
    {
        if (i.Product != AsusDevice.Omni || all.FirstOrDefault(x => x.Vendor == i.Vendor && x.Product == i.Product && x.OutLength > 0 && x.Path.Contains("mi_02&col01", StringComparison.OrdinalIgnoreCase) && AsusDevice.Unit(x.Path) == AsusDevice.Unit(i.Path)) is not { } first) return Array.Empty<int>();
        if (_behind.TryGetValue(first.Path, out var known) && known.Length > 0) return known;
        var found = Open(first) is { } p ? AsusDevice.Behind(p) : Array.Empty<int>(); if (found.Length > 0) Say("[ASUS] receptor Omni: " + string.Join(", ", found.Select(n => n.ToString("X4")))); return _behind[first.Path] = found;
    }

    /// <summary>The receiver answers even when what is behind it sleeps.</summary>
    private void AskReceiver(HidInfo i, List<HidInfo> all)
    {
        if (LogitechDevice.Slots(i)[0] != 0xFF && _receivers.Add(i.Product) && all.FirstOrDefault(x => x.Vendor == i.Vendor && x.Product == i.Product && x.UsagePage == 0xFF00 && x.Usage == 1) is { } low)
        { using var q = HidPort.Open(low); if (q is not null && LogitechDevice.ReceiverVersion(q) is { } its) Firmware.Seen($"receptor-{i.Product:X4}", "Receptor de Logitech", "Logitech", DeviceKind.Otro, its); else Say($"[Firmware] el receptor {i.Product:X4} no dice su versión"); }
    }

    private void Drop(Peripheral d)
    {
        var gone = _states.FirstOrDefault(s => s.Name == d.Name && s.Online); d.Dispose(); _taken.RemoveAll(t => t.Device == d); _all = _all.Where(x => x != d).ToArray();
        if (gone is not null) _states = _states.Select(s => s == gone ? s with { Online = false, Charging = false } : s).ToArray();
        Say($"[Aparatos] {d.Name} ya no contesta"); Changed?.Invoke();
    }

    private void Tell(Peripheral d, int percent, bool charging)
    {
        string id = d == _mouse ? "Raton" : d == _headset ? "Auriculares" : "usb-" + d.Id; var now = new DeviceState(d.Kind, d.Name, percent, charging, true) { Id = id };
        if (_states.Contains(now)) return;
        _states = _states.Where(s => s.Id != id && s.Name != d.Name).Append(now).OrderBy(s => s.Kind).ToArray(); Warn(now); Changed?.Invoke();
    }

    // ---- lights --------------------------------------------------------------------------------

    /// <summary>"" its own effect, "seguir" the keyboard's picture, "arcoiris", "respirar" and a colour, or just a colour.</summary>
    public string LightsOf(string id) => Want(_cfg.Gadgets.GetValueOrDefault(id), _all.FirstOrDefault(d => d.Id == id) is { Kind: DeviceKind.Teclado, Lights: LightKind.Keys or LightKind.Whole } b && b.Maker != "Corsair", _cfg.HadEverest);
    /// <summary>Without an Everest, the Lights page is about the keyboard there is. Not so for Corsair's until it is
    /// asked for: their special keys stop answering meanwhile.</summary>
    internal static string Want(string? chosen, bool board, bool everest) => chosen == "propio" ? "" : chosen ?? (board && !everest ? "seguir" : "");
    public void SetLights(string id, string what) { var g = new Dictionary<string, string>(_cfg.Gadgets); g[id] = what == "" ? "propio" : what; _cfg.Gadgets = g; Remembered?.Invoke(); }

    /// <summary>The colour that goes with a choice at a given second. Headsets change slowly: their radio is busy with the sound.</summary>
    internal static int ColourOf(string want, double t, bool headset)
    {
        if (want == "arcoiris") { double h = t / (headset ? 45 : 9) % 1 * 6; double F(double n) => Math.Clamp(Math.Abs((h + n) % 6 - 3) - 1, 0, 1); return (int)(F(0) * 255) << 16 | (int)(F(4) * 255) << 8 | (int)(F(2) * 255); }
        bool breathe = want.StartsWith("respirar"); int c = Lighting.Rgb.TryParse(breathe ? want[8..].Trim() : want, out int v) ? v : 0x30D158;
        return breathe ? Peripheral.Dim(c, (int)(54 + 46 * Math.Sin(t * Math.PI / 2))) : c;
    }
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> _lit = new();
    /// <summary>The colour a device is showing because we say so, or null.</summary>
    public int? Lit(string name) => _lit.TryGetValue(name, out int c) ? c : null;

    private void PaintLoop()
    {
        var painted = new HashSet<Peripheral>(); var bad = new Dictionary<Peripheral, int>(); var quiet = new Dictionary<Peripheral, long>();
        while (!_stop)
        {
            Thread.Sleep(50); var all = _all; painted.RemoveWhere(d => !all.Contains(d)); if (all.Length == 0) { Thread.Sleep(500); continue; }
            (int[] Frame, int[] Band, int Brightness) now = default;
            foreach (var d in all)
            {
                if (d.Lights == LightKind.None) continue; string want = LightsOf(d.Id);
                if (d.Keeps) { Keep(d, want); continue; }
                try
                {
                    if (want == "") { _lit.TryRemove(d.Name, out _); if (painted.Remove(d)) lock (d) d.ReleaseLights(); continue; }
                    if (bad.GetValueOrDefault(d) > 40) continue;
                    if (d.Kind == DeviceKind.Auriculares) { if (Environment.TickCount64 - quiet.GetValueOrDefault(d) < (want is "seguir" or "arcoiris" ? 1500 : 5000)) continue; quiet[d] = Environment.TickCount64; }
                    if (now.Frame is null) now = _picture();
                    bool follow = want == "seguir" && d.Lights != LightKind.Fixed; int c = follow ? Peripheral.Average(now.Band!) : Peripheral.Dim(ColourOf(want, Environment.TickCount64 / 1000.0, d.Kind == DeviceKind.Auriculares), now.Brightness); bool ok;
                    lock (d) ok = d.Gone || (follow ? d.Paint(Peripheral.KeysOf(now.Frame!, now.Brightness), c) : d.Paint(_ => null, c)); _lit[d.Name] = c;
                    if (painted.Add(d)) Say($"[Luces] {d.Name}: {(ok ? "aceptadas" : "no contesta")}");
                    bad[d] = ok ? 0 : bad.GetValueOrDefault(d) + 1; if (bad[d] == 41) Log.Write($"[Luces] {d.Name} no acepta colores, lo dejo");
                }
                catch (Exception ex) { Say($"[Luces] {d.Name}: {ex.Message}"); bad[d] = 100; }
            }
        }
        foreach (var d in painted) lock (d) d.ReleaseLights();
    }

    private readonly Dictionary<Peripheral, (string Has, string Next, long Since)> _kept = new();
    /// <summary>For those that remember their lights: told only when the choice changes, once it stops changing, and
    /// apart, because it takes seconds. What was chosen another day is already inside.</summary>
    private void Keep(Peripheral d, string want)
    {
        if (want == "") _lit.TryRemove(d.Name, out _); else _lit[d.Name] = ColourOf(want, 0, true);
        long now = Environment.TickCount64; if (!_kept.TryGetValue(d, out var k)) k = (want, want, now);
        if (want != k.Next) k = (k.Has, want, now); else if (want != k.Has && now - k.Since > 1200)
        { k = (want, want, now); System.Threading.Tasks.Task.Run(() => { bool ok; lock (d) ok = d.Gone || d.Keep(want); Log.Write($"[Luces] {d.Name}: {(ok ? "guardadas" : "no las ha aceptado")}"); }); }
        _kept[d] = k;
    }

    private readonly HashSet<string> _said = new();
    private void Say(string s) { if (_said.Add(s)) Log.Write(s); }

    /// <summary>Everything we know of that isn't giving its battery right now: paired, or seen before.</summary>
    public IReadOnlyList<DeviceState> Away
    {
        get
        {
            var l = Others.Away.ToList(); var here = States;
            foreach (var k in _cfg.BatteryKnown)
                if (!here.Concat(l).Any(d => d.Name.Equals(k.Name, StringComparison.OrdinalIgnoreCase))) l.Add(new DeviceState(Enum.TryParse<DeviceKind>(k.Kind, out var kind) ? kind : DeviceKind.Otro, k.Name, k.Percent, false, false) { Id = "visto-" + k.Name, Rough = k.Rough });
            return l;
        }
    }
    public event Action? Remembered;
    public void Forget(string name) { lock (_warned) _cfg.BatteryKnown = _cfg.BatteryKnown.Where(k => k.Name != name).ToList(); Remembered?.Invoke(); Changed?.Invoke(); }

    /// <summary>Bluetooth ones aren't kept here: Windows already remembers what is paired.</summary>
    private void Remember(DeviceState d)
    {
        if (!d.Online || d.Id.StartsWith("bt-")) return;
        lock (_warned)
        {
            if (_cfg.BatteryKnown.Any(k => k.Name == d.Name && k.Percent == d.Percent)) return;
            _cfg.BatteryKnown = _cfg.BatteryKnown.Where(k => !k.Name.Equals(d.Name, StringComparison.OrdinalIgnoreCase)).Append(new KnownBattery { Name = d.Name, Kind = d.Kind.ToString(), Percent = d.Percent, Rough = d.Rough }).ToList();
        }
        Remembered?.Invoke();
    }

    private void Warn(DeviceState d)
    {
        Remember(d);
        bool say = false;
        lock (_warned)
            if (d.Online && !d.Charging && d.Percent <= _cfg.LowBattery) say = _warned.Add(d.Id);
            else if (d.Charging || d.Percent > _cfg.LowBattery + 5) _warned.Remove(d.Id);
        if (say) Low?.Invoke(d);
    }

    private void ReadMouse() { var _mouse = this._mouse; MouseDpi = _mouse?.Dpi(); MouseRate = _mouse?.Rate(); MouseRates = _mouse?.Rates() ?? MouseRates; LiftOff = _mouse?.LiftOff(); Changed?.Invoke(); }
    private void ReadHeadset() { var _headset = this._headset; Sidetone = _headset?.Sidetone(); HeadsetLight = _headset?.LightLevel(); HeadsetSleep = _headset?.Sleep(); HeadsetPreset = _headset?.Preset(); Changed?.Invoke(); }

    private void ApplyMouse()
    {
        if (!_cfg.Mouse.Managed || _mouse is not { } _m) return; int dpi = Math.Min(WantedDpi, _m.MaxDpi);
        bool ok = _m.TakeControl(true); ok &= _m.SetDpi(dpi, _cfg.Mouse.LiftOff);
        if (_m.HasRate && _m.Rate() != WantedRate) ok &= _m.SetRate(WantedRate);
        Log.Write($"[Ratón] {_m.Name}: {dpi} DPI, {WantedRate} Hz: {(ok ? "aplicado" : "el ratón no lo ha aceptado")}, ahora {_m.Rate()} Hz");
    }

    private void Do(Action a) { lock (_jobs) _jobs.Enqueue(() => { lock (_mouse ?? new object()) lock (_headset ?? new object()) a(); }); _wake.Set(); }

    public void MouseSettingsChanged() => Do(() => { if (_cfg.Mouse.Managed) ApplyMouse(); else _mouse?.TakeControl(false); ReadMouse(); });
    /// <summary>The profile changed: apply its own sensitivity, if it has one.</summary>
    public void UseProfile(int dpi, int rate) { if (dpi == ProfileDpi && rate == ProfileRate) return; ProfileDpi = dpi; ProfileRate = rate; if (_cfg.Mouse.Managed) MouseSettingsChanged(); }
    /// <summary>Whether a game is in front. Leaving it counts only after a while: a look at a message is no reason to touch the mouse twice.</summary>
    public void Playing(bool now, int wait = 15000)
    {
        if (now == _seen) return; _seen = now; int turn = Interlocked.Increment(ref _turn); if (now == _playing) return;
        if (now) Set(true); else Task.Delay(wait).ContinueWith(_ => { if (turn == Volatile.Read(ref _turn)) Set(false); });
        void Set(bool v)
        {
            _playing = v; if (!_cfg.Mouse.Managed || !_cfg.Mouse.Faster) return;
            Do(() => { if (_mouse is { HasRate: true } m && m.Rate() != WantedRate) { bool ok = m.SetRate(WantedRate); Log.Write($"[Ratón] {(v ? "jugando" : "sin juego")}: {WantedRate} Hz{(ok ? "" : ", no aceptado")}"); ReadMouse(); } });
        }
    }
    /// <summary>A quick change of sensitivity only; 0 lets go of a held one.</summary>
    public void HoldDpi(int dpi) { if (!_cfg.Mouse.Managed) return; _hold = dpi; Do(() => { _mouse?.SetDpi(WantedDpi, _cfg.Mouse.LiftOff); MouseDpi = WantedDpi; }); }
    // ---- the mouse's own memory --------------------------------------------------------------

    /// <summary>What was found the last time it was read; null = not read yet.</summary>
    public string? MemoryInfo { get; private set; }
    public MousePage? MemoryPage { get; private set; }

    /// <summary>Reads the stored profiles and keeps a copy next to the settings.</summary>
    public void ReadMemory() => Do(() =>
    {
        if (_mouse is not LogitechDevice _m) { MemoryInfo = "El ratón no contesta."; Changed?.Invoke(); return; }
        var (info, pages) = _m.ReadMemory(); Log.Write("[Logitech] memoria: " + info); MemoryPage = pages.FirstOrDefault(p => p.Understood);
        if (pages.Count > 0) System.IO.File.WriteAllText(System.IO.Path.Combine(Paths.Data, $"raton-memoria-{DateTime.Now:yyyyMMdd-HHmmss}.txt"), info + "\n" + string.Join("\n", pages.Select(p => $"{p.Sector:X4} {Convert.ToHexString(p.Data)}")));
        MemoryInfo = MemoryPage is { } m ? $"Guardado dentro: {string.Join(", ", m.Steps)} DPI." : pages.Count > 0 ? "Este modelo guarda sus datos con un formato que Veletapp aún no conoce. He sacado una copia y no se toca nada." : "No he podido leer la memoria.";
        Changed?.Invoke();
    });

    /// <summary>Copies the current steps and rate into the mouse, to have them without Veletapp.</summary>
    public void StoreInMouse() => Do(() =>
    {
        if (_mouse is not LogitechDevice _m || MemoryPage is not { } page) return;
        var steps = _cfg.Mouse.Steps.OrderBy(x => x).Take(5).ToList(); int start = Math.Max(0, steps.IndexOf(_cfg.Mouse.Dpi)); var next = page.With(steps, start, _cfg.Mouse.Rate); bool ok = _m.WritePage(next);
        Log.Write("[Logitech] guardar en el ratón: " + (ok ? "correcto" : "ha fallado")); if (!ok) { ok = _m.WritePage(page); MemoryInfo = ok ? "No se ha podido guardar. El ratón conserva lo que tenía." : "No se ha podido guardar. Tienes la copia en la carpeta de datos."; }
        else { MemoryPage = next; MemoryInfo = $"Guardado dentro: {string.Join(", ", next.Steps)} DPI."; }
        Changed?.Invoke();
    });

    public void SetSidetone(int v) => Do(() => { Said("retorno de voz", _headset?.SetSidetone(v)); ReadHeadset(); });
    public void SetHeadsetPreset(int v) => Do(() => { Said("ecualizador propio", _headset?.SetPreset(v)); ReadHeadset(); });
    public void SetHeadsetLight(int v) => Do(() => { Said("luz", _headset?.SetLight(v)); ReadHeadset(); });
    public void SetHeadsetSleep(int v) => Do(() => { Said("apagado automático", _headset?.SetSleep(v)); ReadHeadset(); });
    private static void Said(string what, bool? ok) => Log.Write($"[Auriculares] {what}: {(ok == true ? "aplicado" : "los auriculares no lo han aceptado")}");

    public void Dispose() { Firmware.Dispose(); Others.Dispose(); _stop = true; _wake.Set(); _thread.Join(3000); }
}
