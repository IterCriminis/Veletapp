using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Veletapp.Devices;
using Veletapp.Keyboard;
using Veletapp.Lighting;

namespace Veletapp.Core;

/// <summary>The dial, the mouse's buttons, the profile's sound and sensitivity, and other
/// manufacturers' programs that get in the way.</summary>
internal sealed partial class Controller
{
    // ---- programs that get in the way ------------------------------------------------------

    /// <summary>Base Camp's background service: it uses the keyboard at the same time as us.</summary>
    public bool Meddler { get; private set; }
    /// <summary>The keyboard doesn't take our colours.</summary>
    public bool Stuck => Connected && !Lights.Showing && _refusals > 0;
    private int _refusals; private bool _restarted;

    /// <summary>Plugged in, but it answers nothing: swapping its modules can leave it like that.</summary>
    public bool Mute => _mute >= 2 && !Connected;
    private int _mute;

    private void OnMute(bool mute)
    {
        // While it restarts it isn't there for a moment: that doesn't count as unplugged.
        if (!mute) { if (_mute is > 0 and < 4) return; if (_mute > 0) { _mute = 0; Changed?.Invoke(); } return; }
        if (++_mute == 2) { Log.Write("[USB] el teclado está enchufado pero no contesta"); Changed?.Invoke(); }
        if (_mute is 2 or 4) RestartKeyboard();
    }

    private void LookForMeddler()
    {
        bool now = false;
        foreach (string n in new[] { "BaseCamp.Service", "MountainDisplayPadWorker" }) { var f = Process.GetProcessesByName(n); now |= f.Length > 0; foreach (var p in f) p.Dispose(); }
        if (now == Meddler) return;
        Meddler = now; Log.Write("[Control] servicio de Base Camp: " + (now ? "en marcha" : "parado")); Changed?.Invoke();
        if (!now) { _refusals = 0; _restarted = false; if (_usb is { } u) Lights.Attach(u); }
    }

    private void OnRefused(int times)
    {
        _refusals = times; Changed?.Invoke();
        // With nobody else using it, a restart of the keyboard itself clears it. Once: if that doesn't, it isn't that.
        if (times < 2 || Meddler || _restarted) return;
        _restarted = true; Task.Run(RestartKeyboard);
    }

    public void RestartKeyboard()
    {
        try { Log.Write("[USB] reinicio el teclado"); EverestUsb.Restart(); }
        catch (Exception ex) { Log.Write("[USB] no se ha podido reiniciar: " + ex.Message); }
    }

    /// <summary>Closes K2 and Base Camp. Windows asks for permission because they run as administrator.</summary>
    /// <param name="keepOut">Also stops Base Camp's service from starting with Windows (false: lets it again).</param>
    public static bool CloseRivals(bool? keepOut = null)
    {
        var s = new StringBuilder("/c ");
        foreach (var p in Process.GetProcessesByName("K2.App")) using (p) if (PathOf(p.Id) is { } k2) s.Append($"(start \"\" /wait \"{k2}\" --exit & timeout /t 6 /nobreak & taskkill /F /IM K2.App.exe) & ");
        if (keepOut is bool k) s.Append($"sc config BaseCampService start= {(k ? "demand" : "auto")} & ");
        if (keepOut != false) s.Append("net stop BaseCampService & taskkill /F /IM BaseCamp.Service.exe & taskkill /F /IM MountainDisplayPadWorker.exe & taskkill /F /IM BaseCamp.exe & ");
        s.Append("exit");
        try { using var _ = Process.Start(new ProcessStartInfo("cmd.exe", s.ToString()) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden }); return true; }
        catch (System.ComponentModel.Win32Exception) { return false; }                    // the person said no
    }

    private static string? PathOf(int pid)
    {
        IntPtr h = OpenProcess(0x1000, false, pid); if (h == IntPtr.Zero) return null;
        try { var b = new StringBuilder(1024); int n = b.Capacity; return QueryFullProcessImageNameW(h, 0, b, ref n) ? b.ToString() : null; } finally { CloseHandle(h); }
    }
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint a, bool i, int pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageNameW(IntPtr h, int f, StringBuilder b, ref int n);

    // ---- dial ------------------------------------------------------------------------------

    private readonly Queue<long> _strokes = new(); private int _page = -1, _shownVolume = -1; private DateTime _pageAt;
    private void CountKey() { lock (_strokes) { long now = Environment.TickCount64; _strokes.Enqueue(now); while (_strokes.Peek() < now - 60000) _strokes.Dequeue(); } }
    private int Apm() { lock (_strokes) { long now = Environment.TickCount64; while (_strokes.Count > 0 && _strokes.Peek() < now - 60000) _strokes.Dequeue(); return _strokes.Count; } }

    private void SetupKeyboard(EverestUsb u)
    {
        u.TakeControl();
        if (u.ReadDial() is { } d)
        {
            Log.Write($"[Dial] menús {d.Raw[1]:X2}, pantalla {d.Raw[6]:X2}, protector {d.SaverSeconds} s, apagado {d.OffSeconds} s, numérico {(d.PadSide != 0 ? "sí" : "no")}");
            if (!Config.Dial.Managed && d.SaverSeconds is > 0 and <= 3600 && d.OffSeconds is > 0 and <= 3600)
            { var c = Config.Dial; c.Menus = (int)d.Menus; c.Color = "#" + d.Color.ToString("X6"); c.Saver = d.SaverOn; c.SaverSeconds = d.SaverSeconds; c.Off = d.OffOn; c.OffSeconds = d.OffSeconds; }
        }
        if (Config.Dial.Managed) WriteDial(u);
    }

    /// <summary>Sends the dial's settings after the person changed one.</summary>
    public void DialChanged() { Config.Dial.Managed = true; SaveSoon(); if (_usb is { Busy: false } u) Task.Run(() => WriteDial(u)); }

    private void WriteDial(EverestUsb u)
    {
        if (u.ReadDial() is not { } d) { Log.Write("[Dial] no contesta"); return; }
        var c = Config.Dial; d.Menus = (DialMenus)c.Menus; if (Lighting.Rgb.TryParse(c.Color, out int rgb)) d.Color = rgb;
        d.SaverOn = c.Saver; d.SaverSeconds = Math.Clamp(c.SaverSeconds, 5, 3600); d.OffOn = c.Off; d.OffSeconds = Math.Clamp(c.OffSeconds, 5, 3600);
        var show = DialFeed.Contents.FirstOrDefault(x => x.Id == c.SaverShows); if (show.Id is null) show = DialFeed.Contents[0];
        d.Page = show.Id == "reloj" && !Config.DigitalClock ? 0x14 : show.Page; d.Screen = show.Screen; d.SetScreens(c.Screens);
        // It sometimes misses one, above all just after being plugged in.
        bool ok = false; for (int i = 0; i < 4 && !ok; i++) { if (i > 0) Thread.Sleep(400); ok = u.WriteDial(d); }
        Log.Write("[Dial] ajustes: " + (ok ? "aplicados" : "no aceptados")); _clockAt = DateTime.MinValue;
    }

    /// <summary>Whether the numpad (with its display keys) and the dial are plugged in, and the dial's side.</summary>
    public bool HasPad { get; private set; } = true;
    public bool HasDial { get; private set; }
    public bool DialOnRight { get; private set; } = true;
    private int _padAway, _dialAway; private bool _modulesSaid;

    /// <summary>The keyboard says what it carries. It may say "nothing" for a moment while it is busy,
    /// so a module is only taken for gone after a few answers.</summary>
    private void Modules(DialInfo d)
    {
        _padAway = d.PadSide == 0 ? _padAway + 1 : 0; _dialAway = d.DialSide == 0 ? _dialAway + 1 : 0;
        bool pad = d.PadSide != 0 || HasPad && _padAway < 4, dial = d.DialSide != 0 || HasDial && _dialAway < 4, right = d.DialSide == 0 ? DialOnRight : d.DialSide != 2;
        bool padRight = Config.PadAuto && d.PadSide != 0 ? d.PadSide != 2 : Config.PadOnRight;
        if (pad == HasPad && dial == HasDial && right == DialOnRight && padRight == Config.PadOnRight && _modulesSaid) return;
        bool plugged = dial && !HasDial; HasPad = pad; HasDial = dial; DialOnRight = right; _modulesSaid = true;
        Log.Write($"[Módulos] numérico: {(pad ? d.PadSide == 0 ? "?" : d.PadSide == 2 ? "izquierda" : "derecha" : "no está")}, dial: {(dial ? right ? "derecha" : "izquierda" : "no está")} ({d.PadSide}, {d.DialSide})");
        if (plugged) _clockAt = DateTime.MinValue;
        if (padRight != Config.PadOnRight) { Config.PadOnRight = padRight; ShowEffect(); SaveSoon(); }
        Changed?.Invoke();
    }

    /// <summary>The dial's live pages only show what the PC tells them. Only the one on show is
    /// written, and not for longer than its own screen saver: every write counts as activity.</summary>
    private void FeedDial()
    {
        if (_usb is not { Busy: false } u || u.ReadDial() is not { } d) return;
        Modules(d);
        int vol = d.Page == DialFeed.Volume ? Volume.Read() ?? 0 : -1;
        if (d.Page != _page || vol != _shownVolume) { _page = d.Page; _pageAt = DateTime.Now; }
        int quiet = d.SaverOn ? d.SaverSeconds : int.MaxValue; if (d.OffOn) quiet = Math.Min(quiet, d.OffSeconds);
        if ((DateTime.Now - _pageAt).TotalSeconds > quiet) return;
        var pc = Pc.Read();
        switch (d.Page)
        {
            case DialFeed.Volume: if (vol != _shownVolume) u.DialVolume(vol); break;
            case DialFeed.Cpu: u.DialNumber(0, pc.Cpu); break;
            case DialFeed.Gpu: u.DialNumber(1, pc.Gpu); break;
            case DialFeed.Disk: u.DialNumber(2, Pc.DiskFull()); break;
            case DialFeed.Net: u.DialNumber(3, Pc.NetSpeed()); break;
            case DialFeed.Ram: u.DialNumber(4, pc.Ram); break;
            case DialFeed.Apm: u.DialNumber(5, Apm()); break;
        }
        _shownVolume = vol;
    }

    /// <summary>The picture of one of the Galleon's keys (0-11) or its screen (12); null takes it away.</summary>
    public void DeckPicture(int i, string? file)
    {
        string old = Config.Deck.Pictures[i] ?? "", name = "";
        if (file is not null) { using var src = System.Drawing.Image.FromFile(file); using var b = Pictures.Fit(src, i == GalleonDeck.Keys ? GalleonDeck.Wide : GalleonDeck.KeySize, i == GalleonDeck.Keys ? GalleonDeck.High : GalleonDeck.KeySize); name = $"tecla-{i + 1}-{DateTime.Now:yyyyMMddHHmmss}.png"; b.Save(Path.Combine(Paths.Data, name), System.Drawing.Imaging.ImageFormat.Png); }
        Config.Deck.Pictures[i] = name; if (i == GalleonDeck.Keys && file is not null) Config.Deck.Shows = "imagen"; if (old != "") try { File.Delete(Path.Combine(Paths.Data, old)); } catch (IOException) { } SaveSoon(); Galleon.Redraw();
    }

    /// <summary>Puts a picture in the screen of a Corsair Vanguard. Throws with a reason the person can read.</summary>
    public async Task VanguardPicture(string file, Action<int> progress)
    {
        byte[] points; string name = "pantalla-vanguard.png";
        using (var src = System.Drawing.Image.FromFile(file)) using (var b = Pictures.Fit(src, CorsairDevice.ScreenWidth, CorsairDevice.ScreenHeight)) { points = Pictures.ToPixels(b); b.Save(Path.Combine(Paths.Data, name), System.Drawing.Imaging.ImageFormat.Png); }
        if (await Devices.StoreScreen(points, progress) is { } wrong) throw new IOException(wrong);
        Config.Deck.Vanguard = name; SaveSoon(); Log.Write("[Vanguard] imagen guardada");
    }

    /// <summary>Stores a picture in D1-D4 (0-3) or the dial (-1). Throws with a reason the person can read.</summary>
    public Task StorePicture(int key, string file, Action<int> progress) => Task.Run(() =>
    {
        if (_usb is not { } u) throw new IOException("el teclado no está conectado");
        int w = key < 0 ? EverestUsb.DialWidth : EverestUsb.KeyPicture, h = key < 0 ? EverestUsb.DialHeight : EverestUsb.KeyPicture;
        using var src = System.Drawing.Image.FromFile(file); using var b = Pictures.Fit(src, w, h);
        var pixels = Pictures.ToPixels(b);
        // Now and then it refuses one; starting over from the erasing works.
        try { u.StorePicture(key, pixels, progress); }
        catch (IOException ex) when (key >= 0) { Log.Write("[Pantallas] repito: " + ex.Message); Thread.Sleep(2000); u.StorePicture(key, pixels, progress); }
        string name = $"pantalla-{(key < 0 ? "dial" : "d" + (key + 1))}.png"; b.Save(Path.Combine(Paths.Data, name), System.Drawing.Imaging.ImageFormat.Png);
        Config.Dial.Pictures[key < 0 ? 4 : key] = name; SaveSoon(); Log.Write("[Pantallas] guardada " + name); Changed?.Invoke();
    });

    public int? GameKeys() => _usb?.GameKeys();
    public void SetGameKeys(int mask) { if (_usb is { } u) Task.Run(() => u.SetGameKeys(mask)); }
    public void SetIndicators(bool on) { Config.Indicators = on; SaveSoon(); if (_usb is { } u) Task.Run(() => u.SetIndicators(on)); }
    public Task<bool> FactoryReset() => Task.Run(() => { bool ok = _usb?.FactoryReset() ?? false; Log.Write("[USB] valores de fábrica: " + ok); if (_usb is { } u) Lights.Attach(u); return ok; });

    // ---- mouse buttons, sound and sensitivity ----------------------------------------------

    public KeyAction? ButtonAction(int b) { lock (_gate) return _active.Buttons.TryGetValue(b, out var a) || Config.General.Buttons.TryGetValue(b, out a) ? a : null; }
    private void OnButton(int b, bool down) { if (!down) _press.Up(10000 + b); else if (ButtonAction(b) is { } a) _press.Down(10000 + b, a); }

    private void RunAction(KeyAction a, bool down)
    {
        if (a is { Kind: ActionKind.Dpi, Value: "precision" }) { Devices.HoldDpi(down ? Config.Mouse.Precision : 0); return; }
        if (a is { Kind: ActionKind.Discord, Value: "hablar" }) { ActionRunner.Hold(Scripts.Discord.First(d => d.Id == "hablar").Key, down); return; }
        if (down) Actions.Run(a);
    }

    public void SetButton(Profile p, int b, KeyAction? a) { lock (_gate) { if (a is null) p.Buttons.Remove(b); else p.Buttons[b] = a; } UseProfile(); SaveSoon(); Changed?.Invoke(); }

    /// <summary>With the automatic rate on, the general profile's own would keep it from ever changing.</summary>
    private int RateOf(Profile p) => Rates(p.Rate, p == Config.General, Config.Mouse.Faster);
    internal static int Rates(int own, bool general, bool faster) => general && faster ? 0 : own;

    private void UseProfile()
    {
        Devices.UseProfile(_active.Dpi, RateOf(_active)); Sound.Update(_program, _active.Sound);
        bool any; lock (_gate) any = _active.Buttons.Count + Config.General.Buttons.Count > 0; _buttons.Enable(any);
    }
    public void ProfileDevicesChanged() { UseProfile(); SaveSoon(); }

    private void ChangeDpi(string how)
    {
        var m = Config.Mouse; if (!m.Managed) { Log.Write("[Ratón] activa antes «Veletapp controla el ratón»"); return; }
        var steps = m.Steps.OrderBy(x => x).ToList(); int now = Devices.WantedDpi;
        int want = how switch { "+" => steps.FirstOrDefault(s => s > now, steps[^1]), "-" => steps.LastOrDefault(s => s < now, steps[0]), _ => steps.FirstOrDefault(s => s > now, steps[0]) };
        if (_active.Dpi > 0) { _active.Dpi = want; Devices.UseProfile(want, RateOf(_active)); } else { m.Dpi = want; Devices.HoldDpi(0); }
        SaveSoon();
    }
}
