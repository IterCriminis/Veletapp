using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Veletapp.Devices;
using Veletapp.Keyboard;
using Veletapp.Lighting;
using Veletapp.Sound;
using Veletapp.StreamDeck;

namespace Veletapp.Core;

/// <summary>Everything Veletapp does, apart from showing it: looks after the keyboard's connection,
/// decides which profile applies, and runs keys. Public members may be used from any thread.</summary>
internal sealed partial class Controller : IDisposable
{
    public Config Config { get; }
    public LightEngine Lights { get; } = new();
    public SystemInfo Pc { get; } = new();
    public OpenRgb Rgb { get; }
    public ActionRunner Actions { get; }
    public DeviceHub Devices { get; }
    public SmartLights Room { get; }
    public DeckBridge Deck { get; }
    public Equalizer Sound { get; }
    public Obs Obs { get; }
    public GameFeed Games { get; }
    public Updater Updates { get; }
    private readonly CancellationTokenSource _end = new();
    private readonly MouseButtons _buttons;
    /// <summary>Someone outside the window asked for a page of it.</summary>
    public event Action<string>? OpenPage;

    private readonly object _gate = new(); private readonly Thread _thread; private readonly ManualResetEventSlim _stop = new(false);
    private EverestUsb? _usb; private Profile _active; private Profile? _manual; private string? _program;
    private DateTime _clockAt = DateTime.MinValue; private bool _saveSoon; private DateTime _saveAt;
    private readonly HashSet<int> _held = new(); private volatile bool _screenOff, _locked;

    public Profile Active => _active;
    public string? Program => _program;
    public bool Connected => _usb is not null;
    /// <summary>Another program that is using the keyboard right now, or null.</summary>
    public string? Rival { get; private set; }
    /// <summary>Set while a dialog records keys, so pressing one doesn't also run it.</summary>
    public volatile bool Recording;

    /// <summary>Something worth redrawing changed (connection, profile, effect).</summary>
    public event Action? Changed;
    /// <summary>A key was pressed on the keyboard, by id.</summary>
    public event Action<int>? KeyPressed;

    public Controller(Config cfg)
    {
        Config = cfg; _active = cfg.General; Lights.Brightness = cfg.Brightness; Lights.Ring = cfg.Ring; Lights.PadOnRight = cfg.PadOnRight; Lights.Refused += OnRefused;
        Actions = new ActionRunner(OwnAction);
        Rgb = new OpenRgb(cfg, () => Lights.Frame, () => cfg.Brightness);
        _press = new HoldTap(RunAction); Devices = new DeviceHub(cfg, () => (Lights.Frame, OpenRgb.Bands(Lights.Frame, cfg.Brightness), cfg.Brightness)); Devices.Remembered += SaveSoon;
        Sound = new Equalizer(cfg); Sound.Changed += () => Changed?.Invoke();
        _buttons = new MouseButtons(b => !Recording && ButtonAction(b) is not null, OnButton);
        Obs = new Obs(cfg); Games = new GameFeed(cfg, () => _program); Updates = new Updater(cfg); Updates.Changed += SaveSoon; Lights.Over = DrawOver; Scripts.Listen(DeckOrder, _end.Token);
        Room = new SmartLights(cfg, () => RoomPicture());
        Deck = new DeckBridge(cfg, DeckState, DeckOrder);
        Galleon = new GalleonDeck(cfg, OnDeck, ActionFor, Pc.Read, () => Peripheral.Average(OpenRgb.Bands(Lights.Frame, cfg.Brightness))); Galleon.Changed += () => Changed?.Invoke();
        ShowEffect(); UseProfile();
        _thread = new Thread(Run) { IsBackground = true, Name = "Veletapp control" };
        _thread.Start();
    }

    // ---- loop ------------------------------------------------------------------------------

    private void Run()
    {
        int tick = 0;
        while (!_stop.Wait(250))
            try
            {
                if (tick % 8 == 0) LookForKeyboard();
                if (tick++ % 4 == 0) { FeedDial(); ReadBar(); }
                FollowProgram();
                var idle = SystemInfo.IdleTime();
                Lights.Dark = (Config.OffWithScreen && (_screenOff || _locked)) || (Config.OffAfterMinutes > 0 && idle.TotalMinutes >= Config.OffAfterMinutes);
                Lights.Alarm = Config.GpuAlert && Pc.Read().GpuTemp is double t && t >= (Lights.Alarm ? Config.GpuAlertTemp - 3 : Config.GpuAlertTemp);
                if (Config.SyncClock && _usb is { } u && DateTime.Now - _clockAt > TimeSpan.FromMinutes(30)) { _clockAt = DateTime.Now; u.SetClock(DateTime.Now, Config.DigitalClock, Config.Clock12); }
                if (_saveSoon && DateTime.Now >= _saveAt) SaveNow();
            }
            catch (Exception ex) { Log.Write("[Control] " + ex); }
    }

    private static readonly (string Process, string Name)[] Rivals = { ("K2.App", "K2"), ("BaseCamp", "Base Camp"), ("Base Camp", "Base Camp"), ("BaseCamp.UI", "Base Camp") };

    private void LookForKeyboard()
    {
        string? rival = null;
        foreach (var (process, name) in Rivals)
        {
            var found = Process.GetProcessesByName(process);
            if (found.Length > 0) rival ??= name;
            foreach (var p in found) p.Dispose();
        }
        LookForMeddler();
        if (rival != Rival)
        {
            Rival = rival; Log.Write("[Control] " + (rival is null ? "teclado libre" : $"{rival} está abierto: le cedo el teclado"));
            if (rival is not null) Disconnect(restoreKeys: true);
            Changed?.Invoke();
        }
        if (rival is not null || _usb is not null) return;

        var usb = EverestUsb.TryOpen(Log.Write, out bool mute);
        if (usb is null) { OnMute(mute); return; }
        _mute = 0;
        if (!Config.HadEverest) { Config.HadEverest = true; SaveSoon(); }
        usb.Key += (usage, down) => { if (KeyMap.FromUsage(usage) is { } k) OnKey(k.Id, down); };
        usb.DisplayKey += (i, down) => OnKey(KeyMap.Display1 + i, down);
        usb.Crown += right => { int id = right ? KeyMap.DialRight : KeyMap.DialLeft; OnKey(id, true); OnKey(id, false); };
        usb.Lost += why => { Log.Write("[USB] teclado desconectado: " + why); ThreadPool.QueueUserWorkItem(_ => { Disconnect(false, usb); Changed?.Invoke(); }); };
        lock (_gate) _usb = usb;
        Log.Write("[USB] teclado conectado");
        _clockAt = DateTime.MinValue;
        lock (_silent) _silent.Clear();
        ApplyKeys(firstTime: true);
        SetupKeyboard(usb);
        Lights.Attach(usb);
        Changed?.Invoke();
    }

    private void Disconnect(bool restoreKeys, EverestUsb? only = null)
    {
        EverestUsb? u;
        lock (_gate) { u = _usb; if (u is null || (only is not null && only != u)) return; _usb = null; }
        lock (_held) _held.Clear(); _press.Forget();
        Lights.Attach(null);
        if (restoreKeys) RestoreKeys(u);
        u.Dispose();
    }

    // ---- profiles --------------------------------------------------------------------------

    private void FollowProgram()
    {
        string? p = SystemInfo.FrontProgram();
        if (p is null || p == "Veletapp") return;     // looking at Veletapp isn't using another program
        // Asked every time: a game may open in a window and fill the screen later.
        Devices.Playing(Veletapp.Sound.SoundPresets.IsGame(p) || Veletapp.Sound.GameLibrary.LooksPlayed(p, SystemInfo.FullScreen(), SystemInfo.OwnsScreen()));
        if (p == _program) return;
        _program = p;
        Choose(); Sound.Update(p, _active.Sound);
    }

    private void Choose()
    {
        Profile want;
        lock (_gate)
            want = (Config.AutoProfiles ? Config.Profiles.Skip(1).FirstOrDefault(x => x.Programs.Any(n => string.Equals(n.Trim(), _program, StringComparison.OrdinalIgnoreCase))) : null)
                   ?? (_manual is not null && Config.Profiles.Contains(_manual) ? _manual : Config.General);
        if (want != _active) Activate(want);
    }

    private void Activate(Profile p)
    {
        _active = p; Log.Write("[Perfil] " + p.Name);
        ShowEffect(); ApplyKeys(); UseProfile(); Changed?.Invoke();
    }

    /// <summary>Chosen by hand: stays until a program with its own profile comes to the front.</summary>
    public void Select(Profile p) { _manual = p; if (p != _active) Activate(p); }

    /// <summary>Call after adding, removing or editing profiles.</summary>
    public void ProfilesEdited() { if (!Config.Profiles.Contains(_active)) Activate(Config.General); Choose(); UseProfile(); SaveSoon(); Changed?.Invoke(); }

    // ---- light -----------------------------------------------------------------------------

    /// <summary>(Re)starts the active profile's effect with its current settings.</summary>
    public void ShowEffect()
    {
        var l = _active.Light;
        Rgb_(l.Color1, 0xFF7A2F, out int c1); Rgb_(l.Color2, 0x2447FF, out int c2);
        var colors = new KeyFxColors(l.Colors == ColorKind.Arcoiris, l.Colors == ColorKind.Dos, c1, c2);
        int speed = Math.Clamp(l.Speed, 0, 100); var kind = l.Effect; bool right = Config.PadOnRight; Lights.PadOnRight = right; Lights.Ring = Config.Ring; var paint = new Dictionary<int, string>(l.Paint); var amb = Config.Ambilight;
        Lights.Show(() =>
        {
            var b = KeyMap.LightBoard(right);
            return kind switch
            {
                EffectKind.Ambilight => new AmbilightFx(b, amb, speed, new ScreenGrabber(amb.CaptureFps, p => amb.GameFor(p) is not null, Log.Write)),
                EffectKind.Musica => new MusicFx(b, colors, speed, new LoopbackSpectrum(MusicFx.Bands, Log.Write)),
                EffectKind.Ondas => new RippleFx(b, colors, speed),
                EffectKind.Fuego => new FireFx(b, colors, speed),
                EffectKind.Lluvia => new RainFx(b, colors, speed),
                EffectKind.Ola => new WaveFx(b, colors, speed),
                EffectKind.Respiracion => new SolidFx(b, colors, speed, true),
                EffectKind.Fijo => new SolidFx(b, colors, speed, false),
                EffectKind.Reactiva => new ReactiveFx(b, colors, speed),
                EffectKind.Tornado => new TornadoFx(b, colors, speed),
                EffectKind.Pintado => new PaintedFx(EverestUsb.LedCount, paint),
                EffectKind.EstadoPc => new PcMonitorFx(b, Pc),
                _ => new DarkFx(),
            };
        });
        static void Rgb_(string s, int otherwise, out int c) { if (!Lighting.Rgb.TryParse(s, out c)) c = otherwise; }
    }

    private volatile (double, int)?[] _bar = new (double, int)?[3];
    private void ReadBar()
    {
        var b = Config.Bar; var pc = Pc.Read(); var now = new (double, int)?[3];
        for (int i = 0; i < 3; i++)
            now[i] = b[i] switch
            {
                "cpu" => (pc.Cpu / 100, PcMonitorFx.Heat(pc.Cpu, 30, 95)), "gpu" => (pc.Gpu / 100, PcMonitorFx.Heat(pc.Gpu, 30, 95)), "ram" => (pc.Ram / 100, PcMonitorFx.Heat(pc.Ram, 40, 95)),
                "temp" => pc.GpuTemp is double t ? ((t - 30) / 60, PcMonitorFx.Heat(t, 45, 85)) : null, "volumen" => Volume.Read() is int v ? (v / 100.0, 0x3C8CFF) : null,
                "raton" => Charge(DeviceKind.Raton), "auriculares" => Charge(DeviceKind.Auriculares), _ => null,
            };
        _bar = now;
        (double, int)? Charge(DeviceKind k) => Devices.State(k) is { Online: true } d ? (Math.Max(0.05, d.Percent / 100.0), PcMonitorFx.Heat(100 - d.Percent, 40, 85)) : null;
    }
    private void DrawOver(int[] f, double t) { Overlay.Bar(f, _bar); if (Games.Now is { } g) Overlay.Game(f, g, t, Games.BombFor, Games.GoalFor, Games.GoalColor); }

    /// <summary>After changing whose legends or which shape the keyboard has.</summary>
    public void ApplyLegends() { Keyboard.Legends.Use(Config.Legends, Config.Shape); ShowEffect(); }

    public void SetBrightness(int v) { Config.Brightness = Lights.Brightness = Math.Clamp(v, 0, 100); SaveSoon(); }
    /// <summary>What the lamps look at: the screen or, with other effects, the keyboard's colours.</summary>
    public int[] RoomPicture() => Lights.Picture is { } p ? Rim.Dim(p, Config.Brightness) : Rim.FromBands(OpenRgb.Bands(Lights.Frame, Config.Brightness));
    public void ScreenOff(bool off) => _screenOff = off;
    public void Locked(bool locked) => _locked = locked;

    // ---- keys ------------------------------------------------------------------------------

    private readonly HoldTap _press;
    private void OnKey(int id, bool down)
    {
        if (!down) _press.Up(id);
        lock (_held) { if (!down) { _held.Remove(id); return; } if (!_held.Add(id)) return; }
        CountKey();
        Lights.KeyDown(id);
        KeyPressed?.Invoke(id);
        if (Recording) return;
        if (ActionFor(id) is { } a) _press.Down(id, a);
    }

    /// <summary>The keys with a screen that a keyboard may carry apart. Its dials do something even before being told.</summary>
    public GalleonDeck Galleon { get; }
    private void OnDeck(int id, bool down)
    {
        if (id < KeyMap.DeckDial || ActionFor(id) is not null || Recording) { OnKey(id, down); return; }
        if (down && DialDefault(id) is { } a) RunAction(a, true);
    }
    internal static KeyAction DialDefault(int id) => (id - KeyMap.DeckDial) switch
    {
        0 => new KeyAction { Kind = ActionKind.Multimedia, Value = "voldown" }, 1 => new KeyAction { Kind = ActionKind.Multimedia, Value = "volup" }, 2 => new KeyAction { Kind = ActionKind.Multimedia, Value = "mute" },
        3 => new KeyAction { Kind = ActionKind.Brillo, Value = "-" }, 4 => new KeyAction { Kind = ActionKind.Brillo, Value = "+" }, _ => new KeyAction { Kind = ActionKind.Efecto, Value = "siguiente" },
    };

    public KeyAction? ActionFor(int id)
    {
        lock (_gate) return _active.Keys.TryGetValue(id, out var a) || Config.General.Keys.TryGetValue(id, out a) ? a : null;
    }

    private readonly HashSet<int> _silent = new();

    /// <summary>Tells the keyboard which keys must stop typing because they now do something else.</summary>
    public void ApplyKeys(bool firstTime = false)
    {
        if (_usb is not { } usb) return;
        lock (_silent)
        {
            HashSet<int> want;
            lock (_gate) want = _active.Keys.Keys.Concat(Config.General.Keys.Keys).ToHashSet();
            // A previous run that ended badly may have left keys silent.
            if (firstTime) foreach (int id in Config.SilentKeys) if (KeyMap.Find(id) is not null) _silent.Add(id);
            bool changed = false;
            foreach (int id in _silent.Where(i => !want.Contains(i)).ToList())
                if (KeyMap.Find(id) is not { Remap: > 0 } k || usb.SetKeySilent(k.Remap, false)) { _silent.Remove(id); changed = true; }
            foreach (int id in want.Where(i => firstTime || !_silent.Contains(i)))
            {
                bool ok = id is >= KeyMap.Display1 and < KeyMap.Display1 + 4 ? usb.ClearDisplayKeyAction(id - KeyMap.Display1)
                        : KeyMap.Find(id) is not { Remap: > 0 } k || usb.SetKeySilent(k.Remap, true);
                if (ok) { _silent.Add(id); changed = true; } else Log.Write("[Teclas] el teclado no ha aceptado el cambio en " + KeyMap.NameOf(id));
            }
            if (changed) { Config.SilentKeys = _silent.ToList(); SaveSoon(); }
        }
    }

    private void RestoreKeys(EverestUsb usb)
    {
        lock (_silent)
        {
            foreach (int id in _silent) if (KeyMap.Find(id) is { Remap: > 0 } k) usb.SetKeySilent(k.Remap, false);
            _silent.Clear(); Config.SilentKeys = new();
        }
    }

    public void SetKey(Profile p, int id, KeyAction? a)
    {
        lock (_gate) { if (a is null) p.Keys.Remove(id); else p.Keys[id] = a; }
        ApplyKeys(); SaveSoon(); Changed?.Invoke();
    }

    private void OwnAction(KeyAction a)
    {
        switch (a.Kind)
        {
            case ActionKind.Brillo: SetBrightness(Config.Brightness + (a.Value == "-" ? -10 : 10)); break;
            case ActionKind.Efecto:
                if (a.Value == "siguiente") _active.Light.Effect = (EffectKind)(((int)_active.Light.Effect + 1) % Enum.GetValues<EffectKind>().Length);
                else if (Enum.TryParse<EffectKind>(a.Value, out var e)) _active.Light.Effect = e; else return;
                ShowEffect(); SaveSoon(); break;
            case ActionKind.Obs: Obs.Do(a.Value); break;
            case ActionKind.Dpi: ChangeDpi(a.Value); break;
            case ActionKind.Sonido: Config.Sound.Fixed = a.Value; Sound.Update(null, _active.Sound); SaveSoon(); break;
            case ActionKind.Perfil: if (Config.Profiles.FirstOrDefault(x => x.Name == a.Value) is { } p) Select(p); break;
        }
        Changed?.Invoke();
    }

    // ---- Stream Deck -----------------------------------------------------------------------

    public static readonly (EffectKind Kind, string Name)[] Effects =
    {
        (EffectKind.Ambilight, "Ambilight"), (EffectKind.Musica, "Música"), (EffectKind.Ondas, "Ondas"), (EffectKind.Reactiva, "Reactiva"), (EffectKind.Fuego, "Fuego"), (EffectKind.Lluvia, "Lluvia"),
        (EffectKind.Ola, "Ola"), (EffectKind.Tornado, "Tornado"), (EffectKind.Respiracion, "Respiración"), (EffectKind.Fijo, "Color fijo"), (EffectKind.Pintado, "Tecla a tecla"), (EffectKind.EstadoPc, "Estado del PC"), (EffectKind.Apagado, "Apagado"),
    };

    private string DeckState()
    {
        var pc = Pc.Read(); string[] names; lock (_gate) names = Config.Profiles.Select(p => p.Name).ToArray();
        return System.Text.Json.JsonSerializer.Serialize(new
        {
            effects = Effects.Select(e => new { id = e.Kind.ToString(), name = L.T(e.Name) }), effect = _active.Light.Effect.ToString(),
            sounds = SoundPresets.All.Select(x => new { id = x.Id, name = L.T(x.Name) }).Prepend(new { id = "", name = L.T("Automático") }), sound = Sound.Current, soundAuto = Config.Sound.Fixed == "",
            obs = Obs.Connected ? new { recording = Obs.Recording, streaming = Obs.Streaming, scenes = Obs.Scenes } : null,
            profiles = names, profile = _active.Name, brightness = Config.Brightness,
            devices = Devices.States.Select(d => new { id = d.Id, kind = d.Kind.ToString(), text = d.Short, name = d.Name, percent = d.Percent, charging = d.Charging, online = d.Online }),
            song = Scripts.NowPlaying() ?? "",
            pc = new { cpu = pc.Cpu, gpu = pc.Gpu, ram = pc.Ram, temp = pc.GpuTemp },
        });
    }

    private void DeckOrder(string order, string value)
    {
        switch (order)
        {
            case "efecto": OwnAction(new KeyAction { Kind = ActionKind.Efecto, Value = value }); break;
            case "perfil": OwnAction(new KeyAction { Kind = ActionKind.Perfil, Value = value }); break;
            case "brillo": OwnAction(new KeyAction { Kind = ActionKind.Brillo, Value = value }); break;
            case "sonido": OwnAction(new KeyAction { Kind = ActionKind.Sonido, Value = value }); break;
            case "obs": Obs.Do(value); break;
            case "spotify": Scripts.ToSpotify(value); break;
            case "abrir": OpenPage?.Invoke(value); break;
        }
    }

    // ---- settings --------------------------------------------------------------------------

    public void SyncClockNow() => _clockAt = DateTime.MinValue;
    /// <summary>Saves after a moment, so dragging a slider doesn't write the file fifty times.</summary>
    public void SaveSoon() { _saveAt = DateTime.Now.AddMilliseconds(800); _saveSoon = true; }
    private void SaveNow() { _saveSoon = false; lock (_gate) lock (_silent) lock (Config.Lights) Config.Save(); }

    public void Dispose()
    {
        _stop.Set(); _thread.Join(3000);
        _end.Cancel(); Updates.Dispose(); Games.Dispose(); Obs.Dispose(); _buttons.Dispose(); Deck.Dispose(); Galleon.Dispose(); Room.Dispose(); Rgb.Dispose(); Devices.Dispose();
        Disconnect(restoreKeys: true);
        Lights.Dispose(); Pc.Stop();
        SaveNow();
        Log.Write("Cerrado");
    }
}
