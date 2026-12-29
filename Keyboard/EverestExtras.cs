using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Veletapp.Keyboard;

/// <summary>Dial pages the person may turn off, as the keyboard numbers them.</summary>
[Flags] internal enum DialMenus { Reloj = 1, Perfil = 2, Luces = 4, Volumen = 8, Brillo = 16, Pc = 32, Apm = 64, Propio = 128, Todos = 255 }

/// <summary>The 29 bytes in which the keyboard keeps the dial's settings. Always start from what
/// was read, so that whatever isn't understood goes back untouched.</summary>
internal sealed class DialInfo
{
    public const int Size = 29;
    public byte[] Raw { get; }
    public DialInfo(byte[] raw) => Raw = raw;

    /// <summary>Where each module is plugged: 0 nowhere, 1 on the right, 2 on the left.</summary>
    public int DialSide => Raw[0];
    public int PadSide => Raw[16];
    /// <summary>The page on show, see <see cref="DialFeed"/>. Writing it chooses the screen saver's content.</summary>
    public int Page { get => Raw[2]; set => Raw[2] = (byte)value; }
    public DialMenus Menus { get => (DialMenus)Raw[1]; set => Raw[1] = (byte)value; }
    public int Color { get => Raw[3] << 16 | Raw[4] << 8 | Raw[5]; set { Raw[3] = (byte)(value >> 16); Raw[4] = (byte)(value >> 8); Raw[5] = (byte)value; } }
    public bool SaverOn { get => (Raw[6] & 1) != 0; set => Raw[6] = (byte)(Raw[6] & ~1 | (value ? 1 : 0)); }
    public bool OffOn { get => (Raw[6] & 2) != 0; set => Raw[6] = (byte)(Raw[6] & ~2 | (value ? 2 : 0)); }
    /// <summary>What the screen shows by itself, in the high half of the byte.</summary>
    public int Screen { get => Raw[6] >> 4; set => Raw[6] = (byte)(Raw[6] & 0x0F | value << 4); }
    public int SaverSeconds { get => Raw[7] | Raw[8] << 8; set { Raw[7] = (byte)value; Raw[8] = (byte)(value >> 8); } }
    /// <summary>Never 0: that stops the screen saver too.</summary>
    public int OffSeconds { get => Raw[9] | Raw[10] << 8; set { Raw[9] = (byte)value; Raw[10] = (byte)(value >> 8); } }
    /// <summary>Brightness of the dial and D1-D4, for the keyboard's five profiles. The small screens only take steps of 25.</summary>
    public void SetScreens(int percent) { byte v = (byte)(0x80 | (Math.Clamp(percent, 0, 100) + 12) / 25 * 25); for (int i = 19; i < Size; i++) Raw[i] = v; }
}

/// <summary>Numbers the dial uses for its live pages.</summary>
internal static class DialFeed
{
    public const int Volume = 65, Cpu = 97, Gpu = 98, Disk = 99, Net = 100, Ram = 101, Apm = 113;
    /// <summary>Name, page code and screen code of everything the screen saver can show.</summary>
    public static readonly (string Id, string Name, int Page, int Screen)[] Contents =
    {
        ("reloj", "Reloj", 0x15, 1), ("imagen", "Tu imagen", 0x01, 0), ("cronometro", "Cronómetro", 0x16, 3), ("temporizador", "Temporizador", 0x17, 4), ("volumen", "Volumen", 0x41, 7), ("brillo", "Brillo", 0x51, 8),
        ("cpu", "Procesador", 0x61, 9), ("gpu", "Gráfica", 0x62, 10), ("disco", "Disco", 0x63, 11), ("red", "Red", 0x64, 12), ("ram", "Memoria", 0x65, 13), ("apm", "Pulsaciones por minuto", 0x71, 14),
    };
}

internal sealed partial class EverestUsb
{
    // ---- dial ------------------------------------------------------------------------------

    public DialInfo? ReadDial()
    {
        var a = Ask(new byte[] { 0x11, 0x14 }, r => r[0] == 0x11 && r[1] == 0x14 && r[3] == 0, 500);
        if (a is null) return null;
        var b = new byte[DialInfo.Size]; Buffer.BlockCopy(a, 4, b, 0, b.Length);
        return Array.TrueForAll(b, x => x == 0) ? null : new DialInfo(b);
    }

    public bool WriteDial(DialInfo d)
    {
        var p = new byte[4 + DialInfo.Size]; p[0] = 0x11; p[1] = 0x14; p[3] = 1; Buffer.BlockCopy(d.Raw, 0, p, 4, DialInfo.Size);
        return Ask(p, r => r[0] == 0x11 && r[1] == 0x14, 800) is not null;
    }

    /// <summary>Slot 0 CPU, 1 graphics, 2 disk, 3 network, 4 memory, 5 keystrokes per minute.</summary>
    public void DialNumber(int slot, double v) => Command(200, 0x11, 0x81, (byte)slot, 0, (byte)Math.Clamp(v, 0, 255));
    public void DialVolume(int percent) => Command(200, 0x11, 0x83, 0, 0, (byte)Math.Clamp(percent, 0, 100));

    // ---- keyboard settings -----------------------------------------------------------------

    /// <summary>Which combinations the keyboard's game mode blocks: 1 Shift+Tab, 2 Alt+F4, 4 Windows, 8 Alt+Tab.</summary>
    public int? GameKeys() => Ask(new byte[] { 0x12, 6 }, r => r[0] == 0x12 && r[1] == 6 && r[3] == 0, 500)?[4];
    public bool SetGameKeys(int mask) => Command(800, 0x12, 6, 0, 1, (byte)mask);
    public bool SetIndicators(bool on) => Command(800, 0x12, 7, 0, 1, on ? (byte)1 : (byte)0);

    /// <summary>Everything as it left the factory. The keyboard goes quiet for about 4 seconds.</summary>
    public bool FactoryReset() => Command(7000, 0x13, 0x40, 0, 0, 1);

    // ---- side ring -------------------------------------------------------------------------

    public const int RingCount = 45;
    // Clockwise from the top left corner: LED numbers of the main body, then of the numpad.
    private static readonly byte[] RingMain = { 13, 14, 15, 7, 6, 5, 4, 3, 2, 1, 0, 9, 8, 10, 11, 12, 30, 29, 28, 27, 26, 25, 24, 23, 22, 21, 20, 19, 18, 17, 16 };
    private static readonly byte[] RingPad = { 44, 43, 42, 41, 40, 39, 38, 37, 36, 35, 34, 33, 32, 31 };

    /// <summary>For each ring LED, the key LED closest to it.</summary>
    public static int[] RingMap(bool padOnRight)
    {
        var map = new int[RingCount];
        var keys = KeyMap.Board(padOnRight); double gap = KeyMap.Width - 22.5;
        double main = padOnRight ? 0 : 4 + gap, pad = padOnRight ? KeyMap.Width - 4 : 0;
        Side(RingMain, main, 18.5, 0, 11, 4, 12); Side(RingPad, pad, 4, 1.4, 3, 4, 3);
        return map;
        void Side(byte[] order, double x, double w, double y0, int top, int right, int bottom)
        {
            for (int i = 0; i < order.Length; i++)
            {
                double px, py, h = KeyMap.Height - y0;
                if (i < top) { px = x + w * (i + .5) / top; py = y0; }
                else if (i < top + right) { px = x + w; py = y0 + h * (i - top + .5) / right; }
                else if (i < top + right + bottom) { px = x + w * (1 - (i - top - right + .5) / bottom); py = KeyMap.Height; }
                else { px = x; int left = order.Length - top - right - bottom; py = y0 + h * (1 - (i - top - right - bottom + .5) / left); }
                double best = double.MaxValue;
                foreach (var k in keys)
                {
                    if (k.Led < 0) continue;
                    double dx = Math.Max(0, Math.Max(k.X - px, px - k.X - k.W)), dy = Math.Max(0, Math.Max(k.Y - py, py - k.Y - k.H)), d = dx * dx + dy * dy;
                    if (d < best) { best = d; map[order[i]] = k.Led; }
                }
            }
        }
    }

    public bool SendRing(int[] frame, int[] map, int brightness, int timeoutMs = 30)
    {
        bool ok = true; int at = 0;
        lock (_io)
            for (int page = 0; page < 3; page++)
            {
                var p = new byte[Size]; p[0] = 0x14; p[1] = 0x2D; p[2] = 0x0A; p[4] = (byte)page; p[5] = 0xFF;
                for (int i = 0; i < (page < 2 ? 19 : 7); i++, at++)
                {
                    int c = Lighting.Rgb.Scale(frame[map[at]], brightness / 100.0);
                    p[7 + i * 3] = (byte)(c >> 16); p[8 + i * 3] = (byte)(c >> 8); p[9 + i * 3] = (byte)c;
                }
                ok &= Send(p, r => r[0] == 0x14, timeoutMs);
            }
        return ok;
    }

    // ---- slow channel: pictures and restart ------------------------------------------------

    /// <summary>A picture is being stored; everything else waits.</summary>
    public volatile bool Busy;

    public const int KeyPicture = 72, DialWidth = 240, DialHeight = 204;

    private static SafeFileHandle OpenSlow()
    {
        var h = FindPath() is { } path ? CreateFileW(path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero) : throw new IOException("no encuentro el teclado");
        return h.IsInvalid ? throw new IOException("Windows no deja abrir el teclado") : h;
    }
    private static void Put(SafeFileHandle h, ReadOnlySpan<byte> data)
    {
        var b = new byte[Size + 1]; data.CopyTo(b.AsSpan(1));
        if (!HidD_SetFeature(h, b, b.Length)) throw new IOException($"el teclado no acepta el envío ({Marshal.GetLastWin32Error()})");
    }
    private static byte[] Fetch(SafeFileHandle h)
    {
        var b = new byte[Size + 1];
        return HidD_GetFeature(h, b, b.Length) ? b.AsSpan(1).ToArray() : new byte[Size];
    }
    private static bool Took(byte[] r) => r[2] == 0x10 && r[3] == 0xFA;

    /// <summary>Restarts the keyboard's processor, like unplugging it for a moment.</summary>
    public static void Restart() { using var h = OpenSlow(); Put(h, new byte[] { 0xAA, 0x55, 0x7F }); }

    /// <summary>Stores a picture (16-bit colour) in display key 0-3, or in the dial with -1.
    /// A key takes about 20 seconds; the dial about a minute, and must not be cut short.</summary>
    public void StorePicture(int key, byte[] pixels, Action<int> progress)
    {
        int want = key < 0 ? DialWidth * DialHeight * 2 : KeyPicture * KeyPicture * 2;
        if (pixels.Length != want) throw new ArgumentException("tamaño de imagen");
        lock (_io)
        {
            Busy = true;
            try
            {
                using var h = OpenSlow();
                progress(2);
                if (key >= 0)
                {
                    Command(1000, 0x11, 0x12); for (int i = 0; i < 3; i++) { Command(500, 0x11, 0x14); Thread.Sleep(50); }
                    Fetch(h);
                    Erase(h, key); for (int i = 0; i < 11; i++) { Thread.Sleep(500); progress(5 + 3 * i); }
                    Erase(h, key); Thread.Sleep(2000);
                }
                progress(45);
                int sum = 0; foreach (byte b in pixels) sum += b;
                int blocks = pixels.Length / 256;
                var about = new byte[] { 0xAA, 0x55, 0x10, 0x80, (byte)(blocks & 0xFF), (byte)(blocks >> 8), (byte)sum, (byte)(sum >> 8), 0, 0, 2, 1, (byte)Math.Max(0, key) };
                bool ready = false;
                for (int attempt = 0; attempt < 3 && !ready; attempt++)
                {
                    if (attempt > 0) Thread.Sleep(3000);
                    Put(h, new byte[] { 0xAA, 0x55, 0x21, key < 0 ? (byte)3 : (byte)4 }); Fetch(h);
                    Put(h, new byte[] { 0xAA, 0x55, 0x22, 0 }); Fetch(h);
                    Put(h, about);
                    for (int i = 0; i < 80 && !ready; i++) { Thread.Sleep(140); ready = Took(Fetch(h)); }
                }
                if (!ready) throw new IOException("el teclado no ha aceptado la imagen");
                int done = 0, tries = 0;
                while (done < pixels.Length)
                {
                    Put(h, pixels.AsSpan(done, Size)); Thread.Sleep(key < 0 ? 12 : 30);
                    if (Took(Fetch(h))) { done += Size; tries = 0; progress(45 + (int)(55L * done / pixels.Length)); }     // otherwise it was busy: same piece again
                    else if (++tries > 200) throw new IOException("el teclado ha dejado de responder a mitad de la imagen");
                }
                if (key >= 0) { Command(500, 0x11, 0x14); Thread.Sleep(1500); }
            }
            finally { Busy = false; }
        }
    }

    private static void Erase(SafeFileHandle h, int key)
    {
        for (int part = 1; part <= 2; part++)
        {
            Put(h, new byte[] { 0xAA, 0x55, 0x21, (byte)(key * 2 + part) }); Fetch(h);
            for (int i = 0; i < 100; i++) { Thread.Sleep(30); Put(h, new byte[] { 0xAA, 0x55, 0x80, 0 }); var r = Fetch(h); if (r[2] == 0x80 && r[3] == 0xFA) break; }
            Put(h, new byte[] { 0xAA, 0x55, 0x21, 0 }); Fetch(h);
        }
    }

    [DllImport("hid.dll", SetLastError = true)] private static extern bool HidD_SetFeature(SafeFileHandle h, byte[] b, int n);
    [DllImport("hid.dll", SetLastError = true)] private static extern bool HidD_GetFeature(SafeFileHandle h, byte[] b, int n);
}
