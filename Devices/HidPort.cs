using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Veletapp.Devices;

internal sealed record HidInfo(string Path, int Vendor, int Product, int UsagePage, int Usage, int InLength, int OutLength, string Name, int FeatureLength = 0);

/// <summary>A vendor HID channel for question-and-answer use. Reads run in the background so that
/// messages nobody asked for never pile up.</summary>
internal sealed class HidPort : IDisposable
{
    private readonly FileStream? _s; private readonly SafeFileHandle? _settings; private readonly int _in, _out; private volatile bool _closed;
    private readonly object _ask = new(), _wait = new(); private Func<byte[], bool>? _match; private byte[]? _answer;

    public bool Closed => _closed;
    /// <summary>Everything that arrives, answers included. Reader thread.</summary>
    public event Action<byte[]>? Got;
    /// <summary>Changes a settings page of a device that is open for messages.</summary>
    public bool Feature(byte[] report) { if (_closed || _s is null) return false; try { return HidD_SetFeature(_s.SafeFileHandle, report, report.Length); } catch (ObjectDisposedException) { return false; } }

    private HidPort(SafeFileHandle h, HidInfo i)
    {
        _in = i.InLength; _out = i.OutLength;
        _s = new FileStream(h, FileAccess.ReadWrite, 0, isAsync: true);
        new Thread(Loop) { IsBackground = true, Name = "Veletapp HID " + i.Product.ToString("X4") }.Start();
    }

    private HidPort(SafeFileHandle h) => _settings = h;
    /// <summary>For devices spoken to through their settings pages. Windows keeps mice and keyboards to
    /// itself, but lets anyone change those without opening them for reading.</summary>
    public static HidPort? OpenSettings(HidInfo i)
    {
        var h = CreateFileW(i.Path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero); if (h.IsInvalid) { h.Dispose(); return null; }
        return new HidPort(h);
    }
    public bool Settings(byte[] report) { lock (_ask) { if (_closed || _settings is null) return false; bool ok = HidD_SetFeature(_settings, report, report.Length); Thread.Sleep(1); return ok; } }
    public byte[]? Settings(byte[] report, Func<byte[], bool> isAnswer, int timeoutMs)
    {
        lock (_ask)
        {
            if (!Settings(report)) return null; long until = Environment.TickCount64 + timeoutMs;
            do { Thread.Sleep(2); if (_closed) return null; var b = new byte[report.Length]; if (HidD_GetFeature(_settings!, b, b.Length) && isAnswer(b)) return b; } while (Environment.TickCount64 < until);
            return null;
        }
    }
    [DllImport("hid.dll")] private static extern bool HidD_SetFeature(SafeFileHandle h, byte[] b, int n);

    public static HidPort? Open(HidInfo i)
    {
        var h = CreateFileW(i.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
        if (h.IsInvalid) { h.Dispose(); return null; }
        try { return new HidPort(h, i); } catch { h.Dispose(); return null; }
    }

    /// <summary>Sends a report (its number in the first byte) and returns the first answer that
    /// <paramref name="isAnswer"/> accepts, or null.</summary>
    public byte[]? Ask(byte[] report, Func<byte[], bool> isAnswer, int timeoutMs)
    {
        lock (_ask)
        {
            if (_closed || _s is null) return null;
            var o = new byte[Math.Max(_out, report.Length)]; report.CopyTo(o, 0);
            lock (_wait) { _match = isAnswer; _answer = null; }
            try
            {
                using var cut = new CancellationTokenSource(1500);
                _s.WriteAsync(o, cut.Token).AsTask().GetAwaiter().GetResult();
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException or UnauthorizedAccessException)
            { lock (_wait) _match = null; return null; }
            lock (_wait)
            {
                long until = Environment.TickCount64 + timeoutMs;
                while (_answer is null && !_closed)
                {
                    long left = until - Environment.TickCount64; if (left <= 0) break;
                    Monitor.Wait(_wait, (int)left);
                }
                _match = null; return _answer;
            }
        }
    }

    /// <summary>For those that never answer.</summary>
    public bool Send(byte[] report)
    {
        lock (_ask)
        {
            if (_closed || _s is null) return false; var o = new byte[Math.Max(_out, report.Length)]; report.CopyTo(o, 0);
            try { using var cut = new CancellationTokenSource(1000); _s.WriteAsync(o, cut.Token).AsTask().GetAwaiter().GetResult(); return true; }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException or UnauthorizedAccessException) { return false; }
        }
    }

    /// <summary>Waits for a message without asking for it.</summary>
    public byte[]? Listen(Func<byte[], bool> isIt, int timeoutMs)
    {
        lock (_ask) lock (_wait)
        {
            _match = isIt; _answer = null; long until = Environment.TickCount64 + timeoutMs;
            while (_answer is null && !_closed) { long left = until - Environment.TickCount64; if (left <= 0) break; Monitor.Wait(_wait, (int)left); }
            _match = null; return _answer;
        }
    }

    /// <summary>Reads one of the device's settings pages.</summary>
    public static bool Feature(HidInfo i, int id, int size)
    {
        using var h = CreateFileW(i.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero); if (h.IsInvalid) return false;
        var b = new byte[size]; b[0] = (byte)id; return HidD_GetFeature(h, b, size);
    }
    [DllImport("hid.dll")] private static extern bool HidD_GetFeature(SafeFileHandle h, byte[] b, int n);

    private void Loop()
    {
        var buf = new byte[Math.Max(8, _in)];
        try
        {
            while (!_closed)
            {
                int n = _s!.ReadAsync(buf, 0, buf.Length).GetAwaiter().GetResult();
                if (n <= 0) break;
                var r = buf.AsSpan(0, n).ToArray();
                Got?.Invoke(r);
                lock (_wait) if (_match is not null && _answer is null && _match(r)) { _answer = r; Monitor.PulseAll(_wait); }
            }
        }
        catch { /* unplugged, or closed by us */ }
        lock (_wait) { _closed = true; Monitor.PulseAll(_wait); }
    }

    public void Dispose() { _closed = true; try { _s?.Dispose(); _settings?.Dispose(); } catch { } }

    // ---- enumeration -----------------------------------------------------------------------

    /// <summary>Every HID channel of the given makers.</summary>
    public static List<HidInfo> List(params int[] vendors)
    {
        var found = new List<HidInfo>();
        HidD_GetHidGuid(out Guid hid);
        IntPtr set = SetupDiGetClassDevsW(ref hid, null, IntPtr.Zero, 0x12);
        if (set == new IntPtr(-1)) return found;
        try
        {
            var item = new InterfaceData { Size = Marshal.SizeOf<InterfaceData>() };
            for (uint i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref hid, i, ref item); i++)
            {
                SetupDiGetDeviceInterfaceDetailW(set, ref item, IntPtr.Zero, 0, out int need, IntPtr.Zero);
                if (need <= 0) continue;
                IntPtr mem = Marshal.AllocHGlobal(need);
                try
                {
                    Marshal.WriteInt32(mem, 8);
                    if (!SetupDiGetDeviceInterfaceDetailW(set, ref item, mem, need, out _, IntPtr.Zero)) continue;
                    string path = Marshal.PtrToStringUni(mem + 4) ?? "";
                    if (!Array.Exists(vendors, v => path.Contains($"vid_{v:x4}", StringComparison.OrdinalIgnoreCase))) continue;
                    if (Describe(path) is { } d) found.Add(d);
                }
                finally { Marshal.FreeHGlobal(mem); }
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
        return found;
    }

    private static HidInfo? Describe(string path)
    {
        using var h = CreateFileW(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);     // no access needed just to look
        if (h.IsInvalid) return null;
        var a = new Attributes { Size = Marshal.SizeOf<Attributes>() };
        if (!HidD_GetAttributes(h, ref a) || !HidD_GetPreparsedData(h, out IntPtr pre)) return null;
        try
        {
            var caps = new ushort[32];
            if (HidP_GetCaps(pre, caps) != 0x110000) return null;
            var name = new byte[254];
            string text = HidD_GetProductString(h, name, name.Length) ? System.Text.Encoding.Unicode.GetString(name).Split('\0')[0].Trim() : "";
            return new HidInfo(path, a.Vendor, a.Product, caps[1], caps[0], caps[2], caps[3], text, caps[4]);
        }
        finally { HidD_FreePreparsedData(pre); }
    }

    [StructLayout(LayoutKind.Sequential)] private struct InterfaceData { public int Size; public Guid Class; public int Flags; public IntPtr Reserved; }
    [StructLayout(LayoutKind.Sequential)] private struct Attributes { public int Size; public ushort Vendor, Product, Version; }
    [DllImport("hid.dll")] private static extern void HidD_GetHidGuid(out Guid g);
    [DllImport("hid.dll")] private static extern bool HidD_GetAttributes(SafeFileHandle h, ref Attributes a);
    [DllImport("hid.dll")] private static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr p);
    [DllImport("hid.dll")] private static extern bool HidD_FreePreparsedData(IntPtr p);
    [DllImport("hid.dll")] private static extern int HidP_GetCaps(IntPtr p, [Out] ushort[] caps);
    [DllImport("hid.dll")] private static extern bool HidD_GetProductString(SafeFileHandle h, byte[] b, int n);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SetupDiGetClassDevsW(ref Guid c, string? e, IntPtr h, uint f);
    [DllImport("setupapi.dll")] private static extern bool SetupDiEnumDeviceInterfaces(IntPtr s, IntPtr d, ref Guid c, uint i, ref InterfaceData o);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] private static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr s, ref InterfaceData i, IntPtr d, int size, out int need, IntPtr info);
    [DllImport("setupapi.dll")] private static extern bool SetupDiDestroyDeviceInfoList(IntPtr s);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string p, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr t);
}
