using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Veletapp.Lighting;

/// <summary>
/// Grabs a tiny picture of the screen on its own thread, several times a second.
///
/// <para>Which part: always the PRIMARY monitor, whatever is on the others. There, the client area
/// of the program in use when it has its own entry in the settings, otherwise the whole monitor.
/// Clicking something on another monitor changes nothing: the last program used on the primary one
/// keeps its look until it closes, is minimised or moves away. The picture stays in memory and is
/// overwritten by the next one; nothing is saved or sent anywhere.</para>
///
/// <para>Normally through <see cref="DesktopDuplicator"/>, which sees every kind of game. While that
/// is unavailable (rotated monitor, another program holding it, a UAC prompt on screen) it falls
/// back to plain GDI, where exclusive fullscreen reads as black, and keeps trying again.</para>
/// </summary>
internal sealed class ScreenGrabber : IScreenSource
{
    private const int W = 160, H = 90;
    private readonly Func<string?, bool> _ownWindow; private readonly Action<string> _log;
    private readonly int _periodMs; private readonly ManualResetEventSlim _stop = new(false);
    private volatile ScreenFrame? _latest;
    private readonly bool _allowDxgi;

    public ScreenFrame? Latest => _latest;

    /// <param name="ownWindow">True when the given foreground process should be cropped to its window.</param>
    public ScreenGrabber(int fps, Func<string?, bool> ownWindow, Action<string> log, bool allowDxgi = true)
    {
        _allowDxgi = allowDxgi;
        _periodMs = 1000 / Math.Clamp(fps, 5, 60); _ownWindow = ownWindow; _log = log;
        new Thread(Run) { IsBackground = true, Name = "Veletapp ambilight", Priority = ThreadPriority.BelowNormal }.Start();
    }

    public void Dispose() => _stop.Set();      // the thread frees its own GDI objects

    private void Run()
    {
        DesktopDuplicator? dup = null; long dupRetryAt = 0; string dupError = ""; byte[]? dupPx = null;
        IntPtr dc = IntPtr.Zero, bmp = IntPtr.Zero, old = IntPtr.Zero;
        try
        {
            dc = CreateCompatibleDC(IntPtr.Zero);
            var bi = new BITMAPINFOHEADER { biSize = Marshal.SizeOf<BITMAPINFOHEADER>(), biWidth = W, biHeight = -H, biPlanes = 1, biBitCount = 32 };
            bmp = CreateDIBSection(dc, ref bi, 0, out IntPtr bits, IntPtr.Zero, 0);
            if (dc == IntPtr.Zero || bmp == IntPtr.Zero) { _log("[Ambilight] GDI setup failed"); return; }
            old = SelectObject(dc, bmp);
            SetStretchBltMode(dc, 3 /* COLORONCOLOR: point sampling, the per-key average does the rest */);

            IntPtr lastWnd = IntPtr.Zero; string? process = null;
            int black = 0; bool warned = false; long frames = 0; double ms = 0;
            var sw = new Stopwatch();
            while (!_stop.IsSet)
            {
                sw.Restart();
                IntPtr wnd = GetForegroundWindow();
                if (!OnPrimary(wnd)) wnd = OnPrimary(lastWnd) ? lastWnd : IntPtr.Zero;
                if (wnd != lastWnd)
                {
                    lastWnd = wnd; process = ProcessOf(wnd);
                    _log($"[Ambilight] following: {process ?? "primary monitor"}" + (_ownWindow(process) ? " (own profile)" : ""));
                }

                // 1) The graphics card's own picture of the primary monitor.
                if (_allowDxgi && dup is null && Environment.TickCount64 >= dupRetryAt)
                {
                    dupRetryAt = Environment.TickCount64 + 2000;
                    try { dup = new DesktopDuplicator(Primary()); dupPx = null; dupError = ""; _log("[Ambilight] capture: DXGI"); }
                    catch (Exception ex) { Report(ex); }
                }
                if (dup is not null)
                    try { dupPx = dup.TryGrab(15) ?? dupPx; }
                    catch (Exception ex) { dup.Dispose(); dup = null; dupPx = null; Report(ex); }

                void Report(Exception ex)
                {
                    if (ex.Message != dupError) _log($"[Ambilight] DXGI not available, using GDI: {dupError = ex.Message}");
                }

                bool haveRegion = Region(wnd, _ownWindow(process), out var r);
                byte[]? px = null; int w = W, h = H;
                if (haveRegion && dup is not null && dupPx is not null)
                {
                    px = Crop(dupPx, dup.Width, dup.Height, r, out w, out h);
                }
                // 2) GDI.
                else if (haveRegion && Grab(dc, r))
                {
                    px = new byte[W * H * 4];
                    GdiFlush();
                    Marshal.Copy(bits, px, 0, px.Length);
                }
                if (px is not null)
                {
                    _latest = new ScreenFrame(px, w, h, process);

                    bool dark = true;
                    for (int i = 0; i < px.Length && dark; i += 4) dark = (px[i] | px[i + 1] | px[i + 2]) == 0;
                    black = dark ? black + 1 : 0;
                    if (!warned && black * _periodMs > 15000)
                    {
                        warned = true;
                        _log("[Ambilight] only black pixels for 15 s - is the game in exclusive fullscreen? Use borderless/windowed fullscreen");
                    }
                }
                ms += sw.Elapsed.TotalMilliseconds;
                if (++frames == 100) _log($"[Ambilight] average grab time {ms / frames:F1} ms");
                _stop.Wait(Math.Max(5, _periodMs - (int)sw.ElapsedMilliseconds));
            }
        }
        catch (Exception ex) { _log("[Ambilight] capture stopped: " + ex); }
        finally
        {
            dup?.Dispose();
            if (old != IntPtr.Zero) SelectObject(dc, old);
            if (bmp != IntPtr.Zero) DeleteObject(bmp);
            if (dc != IntPtr.Zero) DeleteDC(dc);
        }
    }

    /// <summary>The part of a shrunken primary-monitor picture that <paramref name="r"/> (desktop
    /// pixels; the primary monitor starts at 0,0) covers.</summary>
    internal static byte[] Crop(byte[] px, int pw, int ph, int left, int top, int right, int bottom, int mw, int mh, out int w, out int h)
    {
        int x0 = Math.Clamp((int)Math.Round((double)left * pw / mw), 0, pw - 1), y0 = Math.Clamp((int)Math.Round((double)top * ph / mh), 0, ph - 1);
        w = Math.Clamp((int)Math.Round((double)right * pw / mw), x0 + 1, pw) - x0;
        h = Math.Clamp((int)Math.Round((double)bottom * ph / mh), y0 + 1, ph) - y0;
        if (w == pw && h == ph) return px;
        var o = new byte[w * h * 4];
        for (int y = 0; y < h; y++) Buffer.BlockCopy(px, ((y0 + y) * pw + x0) * 4, o, y * w * 4, w * 4);
        return o;
    }

    private static byte[] Crop(byte[] px, int pw, int ph, RECT r, out int w, out int h)
    {
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfoW(Primary(), ref mi);
        return Crop(px, pw, ph, r.Left, r.Top, r.Right, r.Bottom,
            Math.Max(1, mi.rcMonitor.Right), Math.Max(1, mi.rcMonitor.Bottom), out w, out h);
    }

    private static bool Grab(IntPtr dc, RECT r)
    {
        IntPtr screen = GetDC(IntPtr.Zero);
        if (screen == IntPtr.Zero) return false;
        try { return StretchBlt(dc, 0, 0, W, H, screen, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, 0x00CC0020 /* SRCCOPY */); }
        finally { ReleaseDC(IntPtr.Zero, screen); }
    }

    private static bool Region(IntPtr wnd, bool own, out RECT r)
    {
        if (own && !IsIconic(wnd) && GetClientRect(wnd, out r) && r.Right > 0 && r.Bottom > 0)
        {
            var o = new POINT();
            if (ClientToScreen(wnd, ref o)) { r = new RECT { Left = o.X, Top = o.Y, Right = o.X + r.Right, Bottom = o.Y + r.Bottom }; return true; }
        }
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        bool ok = GetMonitorInfoW(Primary(), ref mi);
        r = mi.rcMonitor;
        return ok && r.Right > r.Left && r.Bottom > r.Top;
    }

    /// <summary>The primary monitor is by definition the one holding the desktop's (0,0).</summary>
    private static IntPtr Primary() => MonitorFromPoint(new POINT(), 1 /* default to primary */);

    private static bool OnPrimary(IntPtr wnd) => wnd != IntPtr.Zero && IsWindowVisible(wnd) && !IsIconic(wnd)
        && MonitorFromWindow(wnd, 0 /* null if on none */) == Primary();

    private static string? ProcessOf(IntPtr wnd)
    {
        try
        {
            if (wnd == IntPtr.Zero || GetWindowThreadProcessId(wnd, out uint pid) == 0) return null;
            using var p = Process.GetProcessById((int)pid);
            return p.ProcessName;
        }
        catch { return null; }                  // the process may have just exited
    }

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight; public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr h, ref POINT p);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(POINT p, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfoW(IntPtr m, ref MONITORINFO mi);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER bi, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();
    [DllImport("gdi32.dll")] private static extern bool StretchBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, int sw, int sh, uint rop);
}
