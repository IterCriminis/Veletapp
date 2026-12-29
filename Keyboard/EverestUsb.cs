using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Veletapp.Keyboard;

/// <summary>
/// The Everest Max's vendor HID interface (VID 3282, PID 0001, interface 3): 64-byte reports both
/// ways, no driver, no vendor library, no administrator rights.
///
/// <para>Every command is answered by a report starting with the same byte. Key reports (0x01) and
/// unsolicited status reports arrive on the same pipe, so a command waits for ITS answer and
/// ignores the rest.</para>
/// </summary>
internal sealed partial class EverestUsb : IDisposable
{
    private const int Size = 64;
    public const int LedCount = 133;        // 7 pages of 19; the last few have no key

    private readonly FileStream _pipe;
    private readonly Thread _reader;
    private readonly object _io = new();
    private readonly object _wait = new();
    private Func<byte[], bool>? _match; private byte[]? _answer;
    private volatile bool _closed;
    private readonly byte[] _keys = new byte[29]; private byte _display, _crown;

    /// <summary>HID usage of a key and whether it went down. Raised on the reader thread.</summary>
    public event Action<int, bool>? Key;
    /// <summary>Display key 0-3 (D1-D4). Reader thread.</summary>
    public event Action<int, bool>? DisplayKey;
    /// <summary>One notch of the dial while it is in its Custom mode; true = clockwise.</summary>
    public event Action<bool>? Crown;
    /// <summary>The device went away. Raised once, on the reader thread.</summary>
    public event Action<string>? Lost;

    private EverestUsb(SafeFileHandle handle)
    {
        _pipe = new FileStream(handle, FileAccess.ReadWrite, 0, isAsync: true);
        _reader = new Thread(ReadLoop) { IsBackground = true, Name = "Veletapp teclado" };
        _reader.Start();
    }

    /// <summary>Opens the keyboard, or returns null when it isn't there or doesn't answer.</summary>
    /// <param name="mute">It is plugged in and open, but answers nothing.</param>
    public static EverestUsb? TryOpen(Action<string> log, out bool mute)
    {
        mute = false;
        string? path = FindPath();
        if (path is null) return null;
        var h = CreateFileW(path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
        if (h.IsInvalid) { log($"[USB] no se puede abrir (error {Marshal.GetLastWin32Error()})"); h.Dispose(); return null; }
        EverestUsb? usb = null;
        try
        {
            usb = new EverestUsb(h);
            for (int i = 0; i < 3; i++)
                if (usb.Command(1200, 0x11, 0x12) && usb.Command(1200, 0x11, 0x14)) return usb;
            mute = true;
        }
        catch (Exception ex) { log("[USB] fallo al abrir: " + ex.Message); }
        usb?.Dispose(); h.Dispose();
        return null;
    }

    // ---- lighting --------------------------------------------------------------------------

    /// <summary>Puts the keyboard in host-controlled colour mode and shows the first frame.</summary>
    /// <returns>True when all colour pages were accepted. The mode command's own answer sometimes
    /// goes missing with everything else fine, so it is reported apart.</returns>
    public bool BeginColors(int[] frame, int brightness, out bool modeConfirmed)
    {
        lock (_io)
        {
            var mode = new byte[Size]; Array.Fill(mode, (byte)0xFF);
            mode[0] = 0x14; mode[1] = 0x2C; mode[2] = 0x0A; mode[3] = 0; mode[5] = Percent(brightness);
            TakeControl();
            modeConfirmed = Send(mode, r => r[0] == 0x14, 1000);
            Thread.Sleep(150);
            // Coming from one of its own effects the keyboard answers the first one but stays there.
            modeConfirmed |= Send(mode, r => r[0] == 0x14, 1000);
            Thread.Sleep(150);

            // Selecting an area answers with its current contents, last page first... page 0 ends it.
            SelectArea(3, 1);
            for (int page = 0; page < 3; page++) Command(1000, 0x14, 0xA0, (byte)page, 1);  // no firmware effects on top
            SelectArea(2, 2);
            bool ok = SendColors(frame, brightness, 600);
            if (!ok) Core.Log.Write("[USB] últimas respuestas: " + Recent());
            return ok;
        }
    }

    /// <summary>The PC is in charge from now on. Without it, after another program lets go of the
    /// keyboard, it plays its own effects and ignores our colours.</summary>
    public bool TakeControl() => Command(1000, 0x11, 0x80, 0, 0, 1);

    private readonly System.Collections.Generic.Queue<string> _recent = new();
    private string Recent() { lock (_recent) return string.Join(" | ", _recent); }

    /// <summary>One animation frame, 0xRRGGBB per LED. A lost answer only costs this frame.</summary>
    public bool SendColors(int[] frame, int brightness, int timeoutMs = 30)
    {
        bool ok = true;
        lock (_io)
            for (int page = 0; page < 7; page++) ok &= Send(ColorPage(frame, page, brightness), r => r[0] == 0x14, timeoutMs);
        return ok;
    }

    internal static byte[] ColorPage(int[] frame, int page, int brightness)
    {
        var p = new byte[Size];
        p[0] = 0x14; p[1] = 0x2C; p[3] = 1; p[4] = (byte)page; p[5] = Percent(brightness);
        for (int i = 0; i < 19; i++)
        {
            int led = page * 19 + i, c = led < frame.Length ? frame[led] : 0;
            p[7 + i * 3] = (byte)(c >> 16); p[8 + i * 3] = (byte)(c >> 8); p[9 + i * 3] = (byte)c;
        }
        return p;
    }

    private void SelectArea(byte area, byte kind)
        => Send(new byte[] { 0x11, 0x01, 0, area, kind, 2 }, r => r[0] == 0x11 && r[1] == 1 && r[3] == area && r[4] == 0, 1000);

    private static byte Percent(int v) => (byte)Math.Clamp(v, 0, 100);

    // ---- keys ------------------------------------------------------------------------------

    /// <summary>Makes a key type nothing (its press still reaches <see cref="Key"/>), or gives it
    /// back its normal function. Not stored in the keyboard: unplugging it restores everything.</summary>
    public bool SetKeySilent(int remapId, bool silent)
    {
        lock (_io)
        {
            byte mode = silent ? (byte)0x00 : (byte)0xFF;
            bool ok = Command(1000, 0x12, 0x08, 0, 1);
            ok &= Command(1000, 0x14, 0x20, (byte)remapId, 0, mode);
            return ok & Command(1000, 0x14, 0x20, (byte)remapId, 0, mode);   // Mountain's own software repeats it too
        }
    }

    /// <summary>Gives a display key an empty program to run, so the keyboard stops launching
    /// whatever was stored there and only reports the press.</summary>
    public bool ClearDisplayKeyAction(int index)
    {
        lock (_io) return Command(1000, 0x12, 0x08, 0, 1) & Command(1000, 0x17, (byte)(0xAA + index), 1, 0, 1);
    }

    // ---- dial ------------------------------------------------------------------------------

    /// <summary>Sets the dial's clock; it keeps time by itself afterwards.</summary>
    public bool SetClock(DateTime t, bool digital, bool twelve = false)
        => Command(1000, 0x11, 0x84, 0, 1, 0, 0, (byte)t.Month, (byte)t.Day, (byte)(twelve ? (t.Hour + 11) % 12 + 1 : t.Hour), (byte)t.Minute, (byte)t.Second, digital ? (byte)1 : (byte)0);

    // ---- plumbing --------------------------------------------------------------------------

    private bool Command(int timeoutMs, params byte[] head) => Send(head, r => r[0] == head[0], timeoutMs);

    private bool Send(byte[] data, Func<byte[], bool> isAnswer, int timeoutMs) => Ask(data, isAnswer, timeoutMs) is not null;

    private byte[]? Ask(byte[] data, Func<byte[], bool> isAnswer, int timeoutMs)
    {
        lock (_io)
        {
            if (_closed) return null;
            var report = new byte[Size + 1];                    // Windows wants the report number (0) first
            Buffer.BlockCopy(data, 0, report, 1, Math.Min(Size, data.Length));
            lock (_wait) { _match = isAnswer; _answer = null; }
            try
            {
                using var cut = new CancellationTokenSource(2000);
                _pipe.WriteAsync(report, cut.Token).AsTask().GetAwaiter().GetResult();
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException)
            {
                lock (_wait) _match = null;
                if (ex is IOException) Fail(ex.Message);
                return null;
            }
            lock (_wait)
            {
                long until = Environment.TickCount64 + timeoutMs;
                while (_answer is null && !_closed)
                {
                    long left = until - Environment.TickCount64;
                    if (left <= 0) break;
                    Monitor.Wait(_wait, (int)left);
                }
                _match = null;
                return _answer;
            }
        }
    }

    private void ReadLoop()
    {
        var buf = new byte[Size + 1];
        try
        {
            while (!_closed)
            {
                int n = _pipe.ReadAsync(buf, 0, buf.Length).GetAwaiter().GetResult();
                if (n < 6) { if (n <= 0) { Fail("sin datos"); return; } continue; }
                var r = new byte[Size]; Buffer.BlockCopy(buf, 1, r, 0, n - 1);
                if (r[0] == 0x01) Decode(r);
                else lock (_recent) { _recent.Enqueue(Convert.ToHexString(r, 0, 8)); if (_recent.Count > 24) _recent.Dequeue(); }
                lock (_wait)
                    if (_match is not null && _answer is null && _match(r)) { _answer = r; Monitor.PulseAll(_wait); }
            }
        }
        catch (Exception ex) { Fail(ex.Message); }
    }

    /// <summary>Report 0x01: bytes 1-29 are one bit per HID usage; byte 34 the dial; byte 42 D1-D4.</summary>
    internal void Decode(byte[] r)
    {
        for (int i = 0; i < _keys.Length; i++)
        {
            int changed = r[1 + i] ^ _keys[i];
            _keys[i] = r[1 + i];
            for (int b = 0; changed != 0 && b < 8; b++)
                if ((changed & (1 << b)) != 0) Raise(() => Key?.Invoke(i * 8 + b, (r[1 + i] & (1 << b)) != 0));
        }
        int up = r[34] & 0x60 & ~_crown; _crown = (byte)(r[34] & 0x60);
        if ((up & 0x40) != 0) Raise(() => Crown?.Invoke(false));
        if ((up & 0x20) != 0) Raise(() => Crown?.Invoke(true));
        int d = (r[42] ^ _display) & 0x1E; _display = r[42];
        for (int k = 0; k < 4; k++)
            if ((d & (2 << k)) != 0) Raise(() => DisplayKey?.Invoke(k, (r[42] & (2 << k)) != 0));
    }

    /// <summary>A failing subscriber must not take the reader (and with it the keyboard) down.</summary>
    private static void Raise(Action a)
    {
        try { a(); } catch (Exception ex) { Core.Log.Write("[USB] error al atender una tecla: " + ex); }
    }

    private void Fail(string why)
    {
        lock (_wait) { if (_closed) return; _closed = true; Monitor.PulseAll(_wait); }
        Raise(() => Lost?.Invoke(why));
    }

    public void Dispose()
    {
        lock (_wait) { _closed = true; Monitor.PulseAll(_wait); }
        try { _pipe.Dispose(); } catch { /* the device may already be gone */ }
    }

    // ---- enumeration -----------------------------------------------------------------------

    private static string? FindPath()
    {
        HidD_GetHidGuid(out Guid hid);
        IntPtr set = SetupDiGetClassDevsW(ref hid, null, IntPtr.Zero, 0x12 /* present, interfaces */);
        if (set == new IntPtr(-1)) return null;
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
                    Marshal.WriteInt32(mem, 8);                 // sizeof(SP_DEVICE_INTERFACE_DETAIL_DATA_W) on x64
                    if (!SetupDiGetDeviceInterfaceDetailW(set, ref item, mem, need, out _, IntPtr.Zero)) continue;
                    string p = Marshal.PtrToStringUni(mem + 4) ?? "";
                    if (p.Contains("vid_3282&pid_0001&mi_03", StringComparison.OrdinalIgnoreCase)) return p;
                }
                finally { Marshal.FreeHGlobal(mem); }
            }
            return null;
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
    }

    [StructLayout(LayoutKind.Sequential)] private struct InterfaceData { public int Size; public Guid Class; public int Flags; public IntPtr Reserved; }
    [DllImport("hid.dll")] private static extern void HidD_GetHidGuid(out Guid g);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SetupDiGetClassDevsW(ref Guid c, string? e, IntPtr h, uint f);
    [DllImport("setupapi.dll")] private static extern bool SetupDiEnumDeviceInterfaces(IntPtr s, IntPtr d, ref Guid c, uint i, ref InterfaceData o);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] private static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr s, ref InterfaceData i, IntPtr d, int size, out int need, IntPtr info);
    [DllImport("setupapi.dll")] private static extern bool SetupDiDestroyDeviceInfoList(IntPtr s);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string p, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr t);
}
