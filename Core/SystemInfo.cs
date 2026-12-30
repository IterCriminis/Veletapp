using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Veletapp.Lighting;

namespace Veletapp.Core;

/// <summary>CPU, memory and NVIDIA graphics figures, once a second. Everything here works without
/// administrator rights; the processor's temperature doesn't, so it isn't offered.</summary>
internal sealed class SystemInfo : IPcStatsSource
{
    private readonly object _gate = new(); private PcStats _now;
    private readonly Timer _timer; private long _idle, _total; private IntPtr _gpu; private bool _nvml; private int _busy;

    public string? GpuProblem { get; private set; }

    public SystemInfo()
    {
        try
        {
            if (nvmlInit_v2() == 0 && nvmlDeviceGetHandleByIndex_v2(0, out _gpu) == 0) _nvml = true;
            else GpuProblem = "la gráfica no da datos";
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { GpuProblem = "no hay gráfica NVIDIA"; }
        Log.Write("[PC] gráfica: " + (GpuProblem ?? "NVIDIA, correcta"));
        Sample(null);
        _timer = new Timer(Sample, null, 1000, 1000);
    }

    private void Sample(object? _)
    {
        if (Interlocked.Exchange(ref _busy, 1) != 0) return;
        try
        {
            double cpu = _now.Cpu;
            if (GetSystemTimes(out long idle, out long kernel, out long user))
            {
                long total = kernel + user;                       // kernel time includes the idle time
                if (_total != 0 && total > _total) cpu = 100.0 * (1 - (double)(idle - _idle) / (total - _total));
                _idle = idle; _total = total;
            }
            var mem = new MemoryStatus { Length = Marshal.SizeOf<MemoryStatus>() };
            GlobalMemoryStatusEx(ref mem);
            double gpu = 0; double? temp = null;
            if (_nvml)
            {
                if (nvmlDeviceGetUtilizationRates(_gpu, out var u) == 0) gpu = u.Gpu;
                if (nvmlDeviceGetTemperature(_gpu, 0, out uint t) == 0) temp = t;
            }
            lock (_gate) _now = new PcStats(Math.Clamp(cpu, 0, 100), gpu, mem.Load, null, temp);
        }
        catch (Exception ex) { Log.Write("[PC] " + ex.Message); }
        finally { Volatile.Write(ref _busy, 0); }
    }

    private long _netBytes; private long _netAt; private double _net; private double _disk; private long _diskAt;
    /// <summary>Megabytes per second in and out, and how full the system disk is. Asked by the dial only.</summary>
    public double NetSpeed()
    {
        long now = Environment.TickCount64; if (now - _netAt < 900) return _net;
        long sum = 0; foreach (var n in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
            if (n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up && n.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Loopback) { var s = n.GetIPStatistics(); sum += s.BytesReceived + s.BytesSent; }
        _net = _netAt == 0 || sum < _netBytes ? 0 : (sum - _netBytes) / 1e6 / ((now - _netAt) / 1000.0); _netBytes = sum; _netAt = now; return _net;
    }
    public double DiskFull()
    {
        if (Environment.TickCount64 - _diskAt > 30000) { _diskAt = Environment.TickCount64; var d = new System.IO.DriveInfo(Environment.SystemDirectory[..3]); _disk = 100.0 * (d.TotalSize - d.TotalFreeSpace) / d.TotalSize; }
        return _disk;
    }

    public PcStats Read() { lock (_gate) return _now; }
    /// <summary>Shared by every effect, so an effect going away doesn't stop it.</summary>
    public void Dispose() { }
    public void Stop() => _timer.Dispose();

    // ---- what the person is doing ----------------------------------------------------------

    public static TimeSpan IdleTime()
    {
        var i = new LastInput { Size = 8 };
        return GetLastInputInfo(ref i) ? TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - i.Time)) : TimeSpan.Zero;
    }

    public static string? FrontProgram()
    {
        try
        {
            IntPtr w = GetForegroundWindow();
            if (w == IntPtr.Zero || GetWindowThreadProcessId(w, out uint pid) == 0) return null;
            using var p = Process.GetProcessById((int)pid);
            string name = p.ProcessName;
            if (pid != _lastPid) { _lastPid = pid; Sound.GameLibrary.Saw(name, PathOf(pid)); }
            return name;
        }
        catch { return null; }                                    // closed in the meantime
    }

    /// <summary>The window in front covers its whole monitor, taskbar included.</summary>
    public static bool FullScreen()
    {
        IntPtr w = GetForegroundWindow(); var m = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        return w != IntPtr.Zero && GetWindowRect(w, out var r) && GetMonitorInfo(MonitorFromWindow(w, 2), ref m) && r.Left <= m.All.Left && r.Top <= m.All.Top && r.Right >= m.All.Right && r.Bottom >= m.All.Bottom;
    }
    /// <summary>Windows says a 3D program has the screen for itself, as only games do.</summary>
    public static bool OwnsScreen() => SHQueryUserNotificationState(out int s) == 0 && s == 3;
    [StructLayout(LayoutKind.Sequential)] private struct Box { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public int Size; public Box All, Work; public int Flags; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr w, out Box r);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr w, uint otherwise);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo i);
    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int state);

    private static uint _lastPid;
    /// <summary>Where a program lives; also works with those that don't let themselves be looked into.</summary>
    private static string? PathOf(uint pid)
    {
        IntPtr h = OpenProcess(0x1000, false, pid); if (h == IntPtr.Zero) return null;
        try { var s = new System.Text.StringBuilder(1024); int n = s.Capacity; return QueryFullProcessImageName(h, 0, s, ref n) ? s.ToString() : null; } finally { CloseHandle(h); }
    }
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "QueryFullProcessImageNameW")] private static extern bool QueryFullProcessImageName(IntPtr h, uint flags, System.Text.StringBuilder path, ref int size);

    [StructLayout(LayoutKind.Sequential)] private struct LastInput { public int Size; public uint Time; }
    [StructLayout(LayoutKind.Sequential)] private struct Utilization { public uint Gpu, Memory; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus { public int Length; public uint Load; public ulong A, B, C, D, E, F, G; }

    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInput i);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr w, out uint pid);
    [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus m);
    [DllImport("nvml.dll")] private static extern int nvmlInit_v2();
    [DllImport("nvml.dll")] private static extern int nvmlDeviceGetHandleByIndex_v2(uint i, out IntPtr d);
    [DllImport("nvml.dll")] private static extern int nvmlDeviceGetUtilizationRates(IntPtr d, out Utilization u);
    [DllImport("nvml.dll")] private static extern int nvmlDeviceGetTemperature(IntPtr d, int sensor, out uint t);
}
