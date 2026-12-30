using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using Veletapp.Core;
using Veletapp.Keyboard;
using Veletapp.Lighting;

namespace Veletapp.Devices;

/// <summary>The keys with a screen, the big screen and the two dials that a Corsair Galleon 100 SD has where
/// others have the numpad. Inside it is a Stream Deck; how to talk to it comes from node-elgato-stream-deck
/// (MIT). Never tried on a real one. While Elgato's program is open, that one has it.</summary>
internal sealed class GalleonDeck : IDisposable
{
    public const int Vendor = 0x1B1C, Product = 0x2B18, Keys = 12, KeySize = 160, Wide = 720, High = 384, Message = 1024;
    private readonly Config _cfg; private readonly Action<int, bool> _key; private readonly Func<int, KeyAction?> _action; private readonly Func<PcStats> _pc; private readonly Func<int> _colour;
    private readonly Thread _thread; private readonly AutoResetEvent _wake = new(false); private volatile bool _stop, _again = true;
    private HidPort? _port; private int _feature = 32; private readonly bool[] _down = new bool[Keys + 2]; private readonly string?[] _drawn = new string?[Keys + 1]; private int _light = -1, _ring = -1;

    /// <summary>It is plugged in; Veletapp has it unless <see cref="Busy"/>.</summary>
    public bool Here { get; private set; }
    public bool Busy { get; private set; }
    public event Action? Changed;

    /// <param name="key">A key or a dial, by its id in KeyMap, going down or up.</param>
    public GalleonDeck(Config cfg, Action<int, bool> key, Func<int, KeyAction?> action, Func<PcStats> pc, Func<int> colour)
    {
        _cfg = cfg; _key = key; _action = action; _pc = pc; _colour = colour;
        _thread = new Thread(Run) { IsBackground = true, Name = "Veletapp teclas con pantalla" }; _thread.Start();
    }

    /// <summary>After changing a picture, an action or a setting.</summary>
    public void Redraw() { _again = true; _wake.Set(); }

    private void Run()
    {
        long look = 0, screen = 0;
        while (!_stop)
        {
            try
            {
                long now = Environment.TickCount64;
                if (now >= look) { look = now + (_port is null ? 5000 : 10000); Look(); }
                if (_port is { } p)
                {
                    // It goes back to its own picture if nobody speaks to it.
                    if (p.Closed || !Send(3, 0x27)) { Close(); Tell(false, Busy); }
                    else
                    {
                        if (_again) { _again = false; Array.Clear(_drawn); _light = -1; }
                        if (_light != _cfg.Deck.Brightness) { _light = _cfg.Deck.Brightness; Send(3, 8, (byte)Math.Clamp(_light, 0, 100)); }
                        for (int i = 0; i < Keys; i++) Draw(i);
                        if (now >= screen) { screen = now + 2000; Draw(Keys); }
                        int c = _colour(); if (c != _ring) { _ring = c; for (int i = 0; i < 8; i++) Send(3, 0x24, (byte)i, (byte)(c >> 16), (byte)(c >> 8), (byte)c); }
                    }
                }
            }
            catch (Exception ex) { Log.Write("[Galleon] " + ex.Message); Close(); look = Environment.TickCount64 + 10000; }
            _wake.WaitOne(_port is null ? 2000 : 450);
        }
        Close();
    }

    private void Look()
    {
        var i = HidPort.List(Vendor).FirstOrDefault(IsChannel); bool other = false;
        if (i is not null) { var e = Process.GetProcessesByName("StreamDeck"); other = e.Length > 0; foreach (var x in e) x.Dispose(); }
        if (i is null || other || !_cfg.Deck.On) { Close(); Tell(i is not null, other); return; }
        if (_port is null && HidPort.Open(i) is { } p)
        {
            _port = p; _feature = Math.Max(8, i.FeatureLength); Array.Clear(_down); p.Got += Got; _again = true; _ring = -1; Log.Write($"[Galleon] teclas con pantalla: entra {i.InLength}, sale {i.OutLength}, ajustes {i.FeatureLength}");
        }
        Tell(true, false);
    }
    internal static bool IsChannel(HidInfo i) => i.Vendor == Vendor && i.Product == Product && i.OutLength >= Message && i.Path.Contains("mi_00", StringComparison.OrdinalIgnoreCase);
    private void Tell(bool here, bool busy) { if (here == Here && busy == Busy) return; Here = here; Busy = busy; Changed?.Invoke(); }
    private void Close() { if (_port is not { } p) return; _port = null; p.Got -= Got; p.Dispose(); }

    private bool Send(params byte[] b) { var r = new byte[_feature]; b.CopyTo(r, 0); return _port?.Feature(r) == true; }

    // ---- what is pressed -----------------------------------------------------------------------

    private void Got(byte[] r) { foreach (var (id, down) in Read(r, _down)) _key(id, down); }

    /// <summary>What changed. A turn of the dial is a press and its release for each step.</summary>
    internal static List<(int Id, bool Down)> Read(byte[] r, bool[] held)
    {
        var l = new List<(int, bool)>(); if (r.Length < 7 || r[0] != 1) return l;
        if (r[1] == 0) for (int k = 0; k < Keys && 4 + k < r.Length; k++) { if (r[4 + k] != 0 != held[k]) l.Add((KeyMap.Deck1 + k, held[k] = !held[k])); }
        else if (r[1] == 3)
            for (int d = 0; d < 2; d++)
            {
                int at = KeyMap.DeckDial + d * 3; int v = (sbyte)r[5 + d];
                if (r[4] == 0) { if (v != 0 != held[Keys + d]) l.Add((at + 2, held[Keys + d] = !held[Keys + d])); }
                else if (r[4] == 1) for (int n = Math.Min(10, Math.Abs(v)); n > 0; n--) { l.Add((at + (v > 0 ? 1 : 0), true)); l.Add((at + (v > 0 ? 1 : 0), false)); }
            }
        return l;
    }

    // ---- what they show ------------------------------------------------------------------------

    private void Draw(int i)
    {
        bool big = i == Keys; string file = _cfg.Deck.Pictures[i] ?? ""; var a = big ? null : _action(KeyMap.Deck1 + i); var pc = big && _cfg.Deck.Shows == "pc" ? _pc() : default;
        string what = big ? _cfg.Deck.Shows switch { "imagen" => "imagen " + file, "reloj" => Clock(), _ => $"{Clock()} {pc.Cpu:0} {pc.Gpu:0} {pc.Ram:0} {pc.GpuTemp:0}" } : $"{file}|{a?.Kind}|{a?.Value}|{_cfg.Language}";
        if (_drawn[i] == what || _port is not { } p) return;
        using var b = big ? Screen(_cfg, pc) : Key(file, a); var j = Jpeg(b);
        foreach (var m in big ? ScreenMessages(j) : KeyMessages(i, j)) if (!p.Send(m)) return; _drawn[i] = what;
    }
    private string Clock() => DateTime.Now.ToString(_cfg.Clock12 ? "h:mm" : "H:mm");

    internal static List<byte[]> KeyMessages(int key, byte[] jpeg) => Split(jpeg, 8, (r, part, size, last) => { r[1] = 7; r[2] = (byte)key; r[3] = last; r[4] = (byte)size; r[5] = (byte)(size >> 8); r[6] = (byte)part; r[7] = (byte)(part >> 8); });
    internal static List<byte[]> ScreenMessages(byte[] jpeg) => Split(jpeg, 16, (r, part, size, last) =>
    { r[1] = 0x0C; r[6] = Wide & 255; r[7] = Wide >> 8; r[8] = High & 255; r[9] = High >> 8; r[10] = last; r[11] = (byte)part; r[12] = (byte)(part >> 8); r[13] = (byte)size; r[14] = (byte)(size >> 8); });
    private static List<byte[]> Split(byte[] data, int head, Action<byte[], int, int, byte> fill)
    {
        var l = new List<byte[]>(); int room = Message - head;
        for (int at = 0, part = 0; at < data.Length; at += room, part++) { int n = Math.Min(room, data.Length - at); var r = new byte[Message]; r[0] = 2; fill(r, part, n, (byte)(at + n >= data.Length ? 1 : 0)); Array.Copy(data, at, r, head, n); l.Add(r); }
        return l;
    }

    private static byte[] Jpeg(Bitmap b)
    {
        using var m = new MemoryStream(); using var how = new EncoderParameters(1); how.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 92L);
        b.Save(m, ImageCodecInfo.GetImageEncoders().First(e => e.FormatID == ImageFormat.Jpeg.Guid), how); return m.ToArray();
    }

    private static readonly Color Night = Color.FromArgb(0x14, 0x1B, 0x2D), Raised = Color.FromArgb(0x26, 0x32, 0x50), Ink = Color.FromArgb(0xEE, 0xF2, 0xF8), Dim = Color.FromArgb(0x94, 0xA1, 0xBD), Green = Color.FromArgb(0x4C, 0xC3, 0x8A);

    private static Bitmap? Load(string name) { try { string f = Path.Combine(Paths.Data, name); if (name == "" || !File.Exists(f)) return null; using var s = new MemoryStream(File.ReadAllBytes(f)); using var i = Image.FromStream(s); return new Bitmap(i); } catch { return null; } }

    /// <summary>The person's picture or, without one, the icon and the name of what it does.</summary>
    internal static Bitmap Key(string file, KeyAction? a)
    {
        if (Load(file) is { } own) using (own) return Pictures.Fit(own, KeySize, KeySize);
        var b = new Bitmap(KeySize, KeySize, PixelFormat.Format24bppRgb); using var g = Graphics.FromImage(b); Nice(g); g.Clear(a is null ? Night : Raised); if (a is null) return b;
        string text = Caption(a); using var icon = a.Kind == ActionKind.Abrir ? IconOf(a.Value) : null;
        if (icon is not null) g.DrawImage(icon, new Rectangle(48, 22, 64, 64));
        using var f = new Font("Segoe UI Semibold", text.Length > 22 ? 17 : 21, GraphicsUnit.Pixel); using var ink = new SolidBrush(Ink); using var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord };
        g.DrawString(text, f, ink, icon is null ? new RectangleF(8, 8, 144, 144) : new RectangleF(6, 92, 148, 62), mid); return b;
    }

    internal static string Caption(KeyAction a)
    {
        string Named((string Id, string Name)[] of) => L.T(of.FirstOrDefault(x => x.Id == a.Value).Name ?? a.Value);
        return a.Kind switch
        {
            ActionKind.Abrir => Uri.TryCreate(a.Value.Trim('"', ' '), UriKind.Absolute, out var u) && u.Scheme.StartsWith("http") ? u.Host.Replace("www.", "") : Path.GetFileNameWithoutExtension(a.Value.Trim('"', ' ')),
            ActionKind.Atajo or ActionKind.Texto or ActionKind.Perfil => a.Value, ActionKind.Multimedia => L.T(ActionRunner.Media.FirstOrDefault(m => m.Id == a.Value).Name ?? a.Value), ActionKind.Sistema => Named(ActionRunner.Commands),
            ActionKind.Macro => L.T("Macro"), ActionKind.Brillo => L.T("Brillo") + " " + a.Value, ActionKind.Efecto => a.Value == "siguiente" ? L.T("El siguiente efecto") : L.T(Controller.Effects.FirstOrDefault(e => e.Kind.ToString() == a.Value).Name ?? a.Value),
            ActionKind.Discord => "Discord\n" + L.T(Scripts.Discord.FirstOrDefault(d => d.Id == a.Value).Name ?? ""), ActionKind.Spotify => "Spotify", ActionKind.Obs => "OBS", ActionKind.Microfono => L.T("Micrófono"), ActionKind.Salida => a.Value == "" ? L.T("Salida de sonido") : a.Value,
            ActionKind.VolumenApp => a.Value.Split('|')[^1], ActionKind.Script => Path.GetFileNameWithoutExtension(a.Value.Trim('"', ' ')), ActionKind.Dpi => "DPI", ActionKind.Sonido => L.T("Sonido"), _ => "",
        };
    }
    private static Bitmap? IconOf(string value) { try { string f = value.Trim('"', ' '); if (!File.Exists(f)) return null; using var i = Icon.ExtractAssociatedIcon(f); return i?.ToBitmap(); } catch { return null; } }
    private static void Nice(Graphics g) { g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; }

    /// <summary>The time and, if asked, how the PC is doing.</summary>
    internal static Bitmap Screen(Config cfg, PcStats pc)
    {
        if (cfg.Deck.Shows == "imagen" && Load(cfg.Deck.Pictures[Keys] ?? "") is { } own) using (own) return Pictures.Fit(own, Wide, High);
        var b = new Bitmap(Wide, High, PixelFormat.Format24bppRgb); using var g = Graphics.FromImage(b); Nice(g); g.Clear(Night); bool only = cfg.Deck.Shows != "pc";
        using var ink = new SolidBrush(Ink); using var dim = new SolidBrush(Dim); using var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        using (var f = new Font("Segoe UI Semibold", only ? 190 : 120, GraphicsUnit.Pixel)) g.DrawString(DateTime.Now.ToString(cfg.Clock12 ? "h:mm" : "H:mm"), f, ink, new RectangleF(0, 0, Wide, only ? High : 190), mid);
        if (only) return b;
        using var small = new Font("Segoe UI", 28, GraphicsUnit.Pixel); using var big = new Font("Segoe UI Semibold", 44, GraphicsUnit.Pixel); using var rail = new SolidBrush(Raised); using var bar = new SolidBrush(Green);
        var parts = new[] { ("CPU", pc.Cpu), (pc.GpuTemp is double t ? $"GPU {t:0} °C" : "GPU", pc.Gpu), ("RAM", pc.Ram) };
        for (int i = 0; i < 3; i++)
        {
            float x = 40 + i * 220; g.DrawString(parts[i].Item1, small, dim, x - 5, 208); g.DrawString($"{parts[i].Item2:0} %", big, ink, x - 8, 244);
            g.FillRectangle(rail, x, 312, 190, 12); g.FillRectangle(bar, x, 312, (float)(190 * Math.Clamp(parts[i].Item2, 0, 100) / 100), 12);
        }
        return b;
    }

    public void Dispose() { _stop = true; _wake.Set(); _thread.Join(1500); }
}
