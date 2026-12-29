using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Veletapp.Keyboard;

namespace Veletapp.Core;

internal sealed record RgbDevice(int Index, string Name, int Leds);

/// <summary>Sends the picture on the keyboard to the rest of the PC's lights through a running
/// OpenRGB (its "SDK server" page). Speaks the first version of its network protocol, which every
/// release accepts.</summary>
internal sealed class OpenRgb : IDisposable
{
    private readonly Config _cfg; private readonly Func<int[]> _frame; private readonly Func<int> _brightness;
    private readonly ManualResetEventSlim _stop = new(false);

    public string Status { get; private set; } = "Desactivado";
    public IReadOnlyList<RgbDevice> Devices { get; private set; } = Array.Empty<RgbDevice>();
    public bool Connected { get; private set; }

    public OpenRgb(Config cfg, Func<int[]> frame, Func<int> brightness)
    {
        _cfg = cfg; _frame = frame; _brightness = brightness;
        new Thread(Run) { IsBackground = true, Name = "Veletapp OpenRGB" }.Start();
    }

    private void Run()
    {
        while (!_stop.IsSet)
        {
            if (!_cfg.OpenRgb) { Set("Desactivado", false); _stop.Wait(500); continue; }
            try { Session(); }
            catch (Exception ex) when (ex is SocketException or IOException or InvalidDataException or ObjectDisposedException)
            { Set(Connected ? "Se ha perdido la conexión con OpenRGB; reintentando…" : "No encuentro OpenRGB. Ábrelo y activa su servidor SDK.", false); }
            catch (Exception ex) { Log.Write("[OpenRGB] " + ex); Set("Error: " + ex.Message, false); }
            _stop.Wait(3000);
        }
    }

    private void Set(string s, bool on)
    {
        if (s != Status) Log.Write("[OpenRGB] " + s);
        Status = s; Connected = on; if (!on) Devices = Array.Empty<RgbDevice>();
    }

    private void Session()
    {
        using var tcp = new TcpClient { NoDelay = true, ReceiveTimeout = 5000, SendTimeout = 5000 };
        if (!tcp.ConnectAsync(_cfg.OpenRgbHost, _cfg.OpenRgbPort).Wait(2000)) throw new IOException("sin respuesta");
        var s = tcp.GetStream();
        Packet(s, 0, 50, Encoding.ASCII.GetBytes("Veletapp\0"));
        Packet(s, 0, 0, Array.Empty<byte>());
        int n = BitConverter.ToInt32(Answer(s, 0), 0);
        var found = new List<RgbDevice>();
        for (int i = 0; i < Math.Clamp(n, 0, 256); i++)
        {
            Packet(s, i, 1, Array.Empty<byte>());
            var (name, leds) = ParseDevice(Answer(s, 1));
            found.Add(new RgbDevice(i, name, leds));
        }
        Devices = found;
        Set(found.Count == 1 ? "Conectado: 1 dispositivo" : $"Conectado: {found.Count} dispositivos", true);
        foreach (var d in found) { Log.Write($"[OpenRGB] {d.Name}: {d.Leds} luces"); if (Uses(d)) Packet(s, d.Index, 1100, Array.Empty<byte>()); }

        var last = new Dictionary<int, byte[]>(); int beat = 0;
        while (!_stop.Wait(50) && _cfg.OpenRgb)
        {
            var band = Bands(_frame(), _brightness());
            bool refresh = ++beat % 40 == 0;
            foreach (var d in found)
            {
                if (!Uses(d) || d.Leds == 0) { last.Remove(d.Index); continue; }
                var p = Colors(band, d.Leds);
                if (!refresh && last.TryGetValue(d.Index, out var old) && p.AsSpan().SequenceEqual(old)) continue;
                Packet(s, d.Index, 1050, p); last[d.Index] = p;
            }
        }
    }

    /// <summary>The keyboard itself is ours: OpenRGB lists it too and both would fight over it.</summary>
    internal bool Uses(RgbDevice d) => !IsOurKeyboard(d.Name) && !_cfg.OpenRgbSkip.Contains(d.Name);
    public static bool IsOurKeyboard(string name) => name.Contains("Everest", StringComparison.OrdinalIgnoreCase);

    // ---- colours ---------------------------------------------------------------------------

    private const int BandCount = 12;
    private static readonly int[] BandOf = BuildBands();
    private static int[] BuildBands()
    {
        var b = new int[EverestUsb.LedCount]; Array.Fill(b, -1);
        var board = KeyMap.LightBoard(true);
        for (int i = 0; i < b.Length; i++) if (board.Leds[i].Mapped) b[i] = Math.Min(BandCount - 1, (int)(board.Leds[i].X * BandCount));
        return b;
    }

    /// <summary>The keyboard's picture, left to right, as a strip every other device can follow.</summary>
    internal static int[] Bands(int[] frame, int brightness)
    {
        var sum = new double[BandCount, 3]; var n = new int[BandCount];
        for (int i = 0; i < frame.Length && i < BandOf.Length; i++)
        {
            if (BandOf[i] < 0) continue;
            int c = frame[i], b = BandOf[i]; n[b]++;
            sum[b, 0] += (c >> 16) & 255; sum[b, 1] += (c >> 8) & 255; sum[b, 2] += c & 255;
        }
        var r = new int[BandCount]; double k = Math.Clamp(brightness, 0, 100) / 100.0;
        for (int b = 0; b < BandCount; b++)
            r[b] = n[b] == 0 ? 0 : Lighting.Rgb.Pack(sum[b, 0] / n[b] * k, sum[b, 1] / n[b] * k, sum[b, 2] / n[b] * k);
        return r;
    }

    internal static byte[] Colors(int[] band, int leds)
    {
        var p = new byte[6 + leds * 4];
        BitConverter.GetBytes(p.Length).CopyTo(p, 0); BitConverter.GetBytes((ushort)leds).CopyTo(p, 4);
        for (int i = 0; i < leds; i++)
        {
            double x = leds == 1 ? (band.Length - 1) / 2.0 : i * (band.Length - 1.0) / (leds - 1);
            int a = (int)x, c = Lighting.Rgb.Lerp(band[a], band[Math.Min(a + 1, band.Length - 1)], x - a);
            p[6 + i * 4] = (byte)(c >> 16); p[7 + i * 4] = (byte)(c >> 8); p[8 + i * 4] = (byte)c;
        }
        return p;
    }

    // ---- wire ------------------------------------------------------------------------------

    private static void Packet(Stream s, int device, int id, byte[] body)
    {
        var p = new byte[16 + body.Length];
        "ORGB"u8.CopyTo(p);
        BitConverter.GetBytes(device).CopyTo(p, 4); BitConverter.GetBytes(id).CopyTo(p, 8); BitConverter.GetBytes(body.Length).CopyTo(p, 12);
        body.CopyTo(p, 16);
        s.Write(p);
    }

    private static byte[] Answer(Stream s, int id)
    {
        var h = new byte[16];
        while (true)
        {
            s.ReadExactly(h);
            if (h[0] != 'O' || h[1] != 'R' || h[2] != 'G' || h[3] != 'B') throw new InvalidDataException("no es OpenRGB");
            int len = BitConverter.ToInt32(h, 12);
            if (len is < 0 or > 16_000_000) throw new InvalidDataException("respuesta absurda");
            var b = new byte[len]; s.ReadExactly(b);
            if (BitConverter.ToInt32(h, 8) == id) return b;             // e.g. "device list changed" comes unasked
        }
    }

    /// <summary>Name and number of colours of a device description (protocol version 0).</summary>
    internal static (string Name, int Leds) ParseDevice(byte[] b)
    {
        int o = 8;                                                      // total size, type
        int U16() { int v = BitConverter.ToUInt16(b, o); o += 2; return v; }
        string Str() { int n = U16(); string t = Encoding.UTF8.GetString(b, o, n).TrimEnd('\0'); o += n; return t; }
        string name = Str(); Str(); Str(); Str(); Str();                // description, version, serial, location
        int modes = U16(); o += 4;                                      // active mode
        for (int i = 0; i < modes; i++) { Str(); o += 9 * 4; int c = U16(); o += c * 4; }
        int zones = U16();
        for (int i = 0; i < zones; i++) { Str(); o += 4 * 4; int m = U16(); o += m; }
        int leds = U16();
        for (int i = 0; i < leds; i++) { Str(); o += 4; }
        return (name, U16());
    }

    public void Dispose() => _stop.Set();
}
