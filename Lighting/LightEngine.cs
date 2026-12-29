using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Veletapp.Core;
using Veletapp.Keyboard;

namespace Veletapp.Lighting;

/// <summary>The animation loop: 30 pictures a second from the current effect, to the keyboard when
/// there is one and always to <see cref="Frame"/> for the on-screen preview and the PC's lights.</summary>
internal sealed class LightEngine : IDisposable
{
    private const double PeriodMs = 1000 / 30.0;

    private readonly Thread _thread; private readonly ManualResetEventSlim _stop = new(false);
    private readonly object _gate = new(); private Func<IKeyFx>? _next;
    private volatile IKeyFx? _fx; private volatile EverestUsb? _usb; private volatile bool _setup = true;
    private volatile int[] _frame = new int[EverestUsb.LedCount];

    /// <summary>Last picture, 0xRRGGBB per LED, already dimmed for the screen. Don't modify it.</summary>
    public int[] Frame => _frame;
    /// <summary>What is on the screen, when the effect looks at it; black with the lights off.</summary>
    public int[]? Picture => Dark ? new int[Rim.W * Rim.H] : (_fx as IPicture)?.Picture;
    public int Brightness { get; set; } = 100;
    /// <summary>Lights off without forgetting the effect (screen off, nobody there).</summary>
    public bool Dark { get; set; }
    /// <summary>Makes the F row pulse red.</summary>
    public bool Alarm { get; set; }
    /// <summary>Draws over the effect; gets the picture and the time in seconds.</summary>
    public Action<int[], double>? Over { get; set; }
    public double Fps { get; private set; }
    /// <summary>Lights around the edge: they copy the nearest keys.</summary>
    public bool Ring { get; set; } = true;
    public bool PadOnRight { get; set; } = true;
    /// <summary>The keyboard has refused colours several times in a row.</summary>
    public event Action<int>? Refused;
    /// <summary>Whether the keyboard is showing what is sent.</summary>
    public bool Showing { get; private set; }

    public LightEngine() { _thread = new Thread(Run) { IsBackground = true, Name = "Veletapp luces", Priority = ThreadPriority.AboveNormal }; _thread.Start(); }

    /// <summary>The effect is built on the loop's thread, right before it replaces the old one.</summary>
    public void Show(Func<IKeyFx> make) { lock (_gate) _next = make; }
    public void KeyDown(int id) => _fx?.KeyDown(id);
    public void Attach(EverestUsb? usb) { _usb = usb; _setup = true; }

    private void Run()
    {
        timeBeginPeriod(1);
        var clock = Stopwatch.StartNew(); double started = 0, next = 0, fpsFrom = 0, confirmAt = double.MaxValue; int count = 0, confirms = 0;
        int[]? sent = null; double sentAt = 0; IKeyFx? broken = null; int[]? map = null; bool mapRight = true; int ringBad = 0; bool overBroken = false;
        try
        {
            while (!_stop.IsSet)
            {
                double now = clock.Elapsed.TotalMilliseconds;
                if (now < next) { _stop.Wait(Math.Max(1, (int)(next - now))); continue; }
                next = Math.Max(next + PeriodMs, now - PeriodMs);

                Func<IKeyFx>? make; lock (_gate) { make = _next; _next = null; }
                if (make is not null)
                {
                    _fx?.Dispose(); _fx = null;
                    try { _fx = make(); started = now; } catch (Exception ex) { Log.Write("[Luces] el efecto no arranca: " + ex); }
                }

                var f = new int[EverestUsb.LedCount];
                var fx = _fx;
                if (fx is not null && !Dark && fx != broken)
                    try { fx.Render(f, (now - started) / 1000); }
                    catch (Exception ex) { broken = fx; Array.Clear(f); Log.Write("[Luces] el efecto ha fallado y se detiene: " + ex); }
                if (Over is { } over && !Dark && !overBroken) try { over(f, now / 1000); } catch (Exception ex) { overBroken = true; Log.Write("[Luces] lo de encima ha fallado: " + ex); }
                if (Alarm && !Dark) Pulse(f, now / 1000);
                _frame = f;

                var usb = _usb;
                if (usb is null || usb.Busy) { sent = null; Fps = 0; if (usb is null) Showing = false; else _setup = true; continue; }
                if (now > confirmAt) { _setup = true; confirmAt = double.MaxValue; }
                if (_setup)
                {
                    _setup = false;
                    bool ok = usb.BeginColors(f, Brightness, out bool confirmed);
                    // Right after plugging in, the keyboard may miss a step: look again a bit later.
                    confirms = ok ? (confirmed ? 0 : Math.Min(confirms + 1, 5)) : confirms + 1; Showing = ok; ringBad = 0;
                    if (!ok) Refused?.Invoke(confirms);
                    confirmAt = (!ok || confirms is > 0 and < 5) ? clock.Elapsed.TotalMilliseconds + (ok || confirms < 4 ? 2000 : 15000) : double.MaxValue;
                    if (confirms is > 0 and < 6 || ok) Log.Write($"[Luces] modo de color: colores {(ok ? "aceptados" : "rechazados")}, modo {(confirmed ? "confirmado" : "sin confirmar")}");
                    sent = null; next = clock.Elapsed.TotalMilliseconds; continue;
                }
                if (!Showing) continue;
                // A still picture needs no traffic; repeat it now and then in case one got lost.
                bool same = sent is not null && _sentBrightness == Brightness && f.AsSpan().SequenceEqual(sent);
                if (!same || now - sentAt > 500) {
                    usb.SendColors(f, Brightness);
                    // The ring every other picture: its three packets are a third of the traffic.
                    if (Ring && ringBad < 20 && (count & 1) == 0)
                    {
                        if (map is null || mapRight != PadOnRight) { mapRight = PadOnRight; map = EverestUsb.RingMap(mapRight); }
                        ringBad = usb.SendRing(f, map, Brightness) ? 0 : ringBad + 1;
                        if (ringBad == 20) Log.Write("[Luces] el anillo lateral no contesta, sigo sin él");
                    }
                    sent = f; _sentBrightness = Brightness; sentAt = now; }
                count++;
                if (now - fpsFrom >= 2000) { Fps = count * 1000 / (now - fpsFrom); fpsFrom = now; count = 0; }
            }
        }
        catch (Exception ex) { Log.Write("[Luces] motor detenido: " + ex); }
        finally { _fx?.Dispose(); timeEndPeriod(1); }
    }

    private int _sentBrightness = -1;

    private static void Pulse(int[] f, double t)
    {
        int c = Rgb.Scale(0xFF0000, 0.25 + 0.75 * (0.5 + 0.5 * Math.Sin(t * 6)));
        for (int k = 0; k < 12; k++) if (KeyMap.Find(112 + k) is { } key) f[key.Led] = c;
    }

    public void Dispose() { _stop.Set(); _thread.Join(1500); }

    [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint ms);
}
