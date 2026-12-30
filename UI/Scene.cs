using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Veletapp.Core;
using Veletapp.Devices;
using Veletapp.Keyboard;

namespace Veletapp.UI;

/// <summary>The Veleta at dusk. Its sky is lit by whatever the keyboard is showing.</summary>
internal sealed class Panorama : FrameworkElement
{
    private static readonly Geometry Ridge = G("M0,232 C90,226 170,214 250,196 L322,176 L372,166 L432,140 L486,122 L528,98 L566,82 L598,56 L616,46 L628,64 L632,92 L648,112 L656,134 L694,142 L734,160 L786,164 L842,186 L900,190 L950,204 L1000,208 L1000,300 L0,300 Z"),
        Far = G("M0,190 L70,176 L130,184 L200,160 L262,168 L330,142 L392,154 L470,150 L560,170 L660,150 L720,118 L764,104 L800,126 L856,138 L910,130 L960,150 L1000,146 L1000,300 L0,300 Z"),
        Snow = G("M616,46 L598,56 L566,82 L528,98 L486,122 L432,140 L470,140 L500,132 L520,136 L548,116 L572,118 L590,96 L604,102 L612,80 L620,84 Z M372,166 L322,176 L250,196 L300,194 L340,186 L366,186 L392,172 L420,160 L432,146 Z M694,142 L734,160 L786,164 L760,168 L728,166 L700,154 Z");
    private static readonly Brush FarFill = Theme.Fade("#D11D2748"), Near = Theme.Down("#18213A", 0, "#141B2D", 0.8), Sky = Theme.Down("#ED141B2D", 0, "#80141B2D", 0.5, "#0D141B2D", 1), SnowFill = Theme.Fade("#E6DCE5F4");
    private static readonly int[] Dusk = { 0xE5443B, 0xC94A5A, 0x9A4F86, 0x6A5AA8, 0x4C66B8, 0x3D74BE, 0x3580B4, 0x2F8A9E, 0x2C9382, 0x2F9A6C, 0x3D9E62, 0x55A060 };
    private readonly Controller _c; private readonly double[] _now = new double[36]; private bool _first = true;

    public Panorama(Controller c) { _c = c; IsHitTestVisible = false; ClipToBounds = true; }
    internal static Geometry G(string s) { var g = Geometry.Parse(s); g.Freeze(); return g; }

    /// <summary>The lights as twelve colours, left to right, moving gently; dusk when there are none.</summary>
    internal static LinearGradientBrush Glow(Controller c, double[] now, ref bool first)
    {
        var band = OpenRgb.Bands(c.Lights.Frame, 100); int strongest = 0; foreach (int x in band) strongest = Math.Max(strongest, Math.Max(x >> 16 & 255, Math.Max(x >> 8 & 255, x & 255)));
        double lit = Math.Clamp(strongest / 60.0, 0, 1); var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        for (int i = 0; i < 12; i++)
        {
            for (int k = 0; k < 3; k++) { int s = 16 - 8 * k; double want = (band[i] >> s & 255) * lit + (Dusk[i] >> s & 255) * (1 - lit); ref double v = ref now[3 * i + k]; v = first ? want : v + (want - v) * 0.18; }
            b.GradientStops.Add(new GradientStop(Color.FromRgb((byte)now[3 * i], (byte)now[3 * i + 1], (byte)now[3 * i + 2]), i / 11.0));
        }
        first = false; b.Freeze(); return b;
    }

    protected override void OnRender(DrawingContext d)
    {
        double w = ActualWidth, h = ActualHeight; if (w < 10 || h < 10) return;
        var glow = Glow(_c, _now, ref _first); var all = new Rect(0, 0, w, h);
        d.PushOpacity(0.62); d.DrawRectangle(glow, null, all); d.Pop(); d.DrawRectangle(Sky, null, all);
        // The mountain keeps its proportions; wide windows show more of its sides.
        double s = Math.Max(w / 1000, h / 316);
        d.PushTransform(new MatrixTransform(s, 0, 0, s * 1.06, (w - 1000 * s) * 0.6, h - 300 * s * 1.06 + 2));
        d.DrawGeometry(FarFill, null, Far); d.DrawGeometry(Near, null, Ridge); d.DrawGeometry(SnowFill, null, Snow);
        d.PushOpacity(0.28); d.DrawGeometry(glow, null, Snow); d.Pop(); d.Pop();
    }
}

/// <summary>The light that spills around the keyboard.</summary>
internal sealed class Halo : FrameworkElement
{
    private readonly Controller _c; private readonly double[] _now = new double[36]; private bool _first = true;
    public Halo(Controller c)
    {
        _c = c; IsHitTestVisible = false;
        var m = new RadialGradientBrush { RadiusX = 0.5, RadiusY = 0.5 }; m.GradientStops.Add(new GradientStop(Color.FromArgb(150, 0, 0, 0), 0)); m.GradientStops.Add(new GradientStop(Color.FromArgb(105, 0, 0, 0), 0.7)); m.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 1)); m.Freeze(); OpacityMask = m;
    }
    protected override void OnRender(DrawingContext d) => d.DrawRectangle(Panorama.Glow(_c, _now, ref _first), null, new Rect(0, 0, ActualWidth, ActualHeight));
}

/// <summary>A device, drawn. Faded when it isn't there.</summary>
internal sealed class Portrait : FrameworkElement
{
    private static readonly Geometry
        Speaker = Panorama.G("M34,8 H86 C92,8 96,12 96,18 V104 C96,110 92,114 86,114 H34 C28,114 24,110 24,104 V18 C24,12 28,8 34,8 Z"),
        Phone = Panorama.G("M42,4 H78 C85,4 90,9 90,16 V106 C90,113 85,118 78,118 H42 C35,118 30,113 30,106 V16 C30,9 35,4 42,4 Z");
    private static readonly Brush White = Theme.Down("#F4F7FC", 0, "#AEBBD4", 1), Shell = Theme.Down("#4F5E84", 0, "#263250", 1), Dark = Theme.B("#2A3654"), Key = Theme.B("#6C7BA0");
    private static readonly Pen Line = Pen("#7F8DAA", 1.3);
    private readonly DeviceKind _kind; private readonly bool _on; private readonly Drawing? _drawing; private readonly BoardShape? _board;

    /// <param name="look">One of <see cref="Devices.Desk.Look"/>'s.</param>
    public Portrait(DeviceKind kind, double height, bool on = true, string look = "")
    {
        _kind = kind; _on = on; Opacity = on ? 1 : 0.38; IsHitTestVisible = false;
        if (kind is DeviceKind.Auriculares or DeviceKind.Mando) _drawing = Drawing.All.GetValueOrDefault(look) ?? Drawing.All[kind == DeviceKind.Mando ? "mando" : "cascos-micro"];
        if (kind == DeviceKind.Raton) _drawing = Drawing.All.GetValueOrDefault(look) ?? Drawing.All["raton"];
        // The height is that of a full keyboard; the smaller ones keep the size of their keys.
        if (kind == DeviceKind.Teclado) { _board = BoardShape.Of(look == "" ? "completo" : look); double u = height * 2.75 / 24; Width = (_board.Width + 0.9) * u; Height = (_board.Height + 0.9) * u; return; }
        if (kind == DeviceKind.Raton && _drawing is { } m) { Height = height * m.Height / 120; Width = height * m.Width / 120; return; }
        // Drawings share one scale, so earbuds are smaller than headphones.
        if (_drawing is { } p) { Height = height * p.Height / 134; Width = height * p.Width / 134; return; }
        Height = height; Width = height * 120 / 134.0;
    }
    private static Pen Pen(string c, double w) { var p = new Pen(Theme.B(c), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; p.Freeze(); return p; }

    private static void DrawBoard(DrawingContext d, BoardShape b, double u)
    {
        d.DrawRoundedRectangle(Shell, null, new Rect(0, 0, (b.Width + 0.9) * u, (b.Height + 0.9) * u), u * 0.6, u * 0.6);
        Rect At(double x, double y, double w, double h) => new((x + 0.45) * u + u * 0.08, (y + 0.45) * u + u * 0.08, Math.Max(0.5, (w - 0.16) * u), Math.Max(0.5, (h - 0.16) * u));
        foreach (var k in b.Keys) d.DrawRoundedRectangle(Key, null, At(k.X, k.Y, k.W, k.H), u * 0.15, u * 0.15);
        foreach (var p in b.Parts)
        {
            var r = At(p.X, p.Y, p.W, p.H);
            if (p.Kind == PartKind.Knob) d.DrawEllipse(White, null, new Point(r.X + r.Width / 2, r.Y + r.Height / 2), r.Width / 2, r.Width / 2);
            else d.DrawRoundedRectangle(p.Kind is PartKind.Screen or PartKind.Tile ? Glass : p.Kind == PartKind.Roller ? White : Key, null, r, u * 0.15, u * 0.15);
        }
    }
    private static readonly Brush Glass = Theme.B("#0A0F1C");

    /// <summary>The colour its lights have right now, if we know it.</summary>
    public Func<int?>? Lit;
    private void Glow(DrawingContext d)
    {
        if (Lit?.Invoke() is not int c || c == 0) return; var k = Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c);
        var b = new RadialGradientBrush(Color.FromArgb(210, k.R, k.G, k.B), Color.FromArgb(0, k.R, k.G, k.B)); double w = Math.Max(ActualWidth * 0.95, 40); d.DrawEllipse(b, null, new Point(ActualWidth / 2, ActualHeight * 0.72), w, ActualHeight * 0.62);
    }

    protected override void OnRender(DrawingContext d)
    {
        Glow(d);
        if (_drawing is { } picture) { d.PushTransform(new ScaleTransform(ActualHeight / picture.Height, ActualHeight / picture.Height)); picture.Draw(d, _on); d.Pop(); return; }
        if (_board is { } b) { DrawBoard(d, b, ActualWidth / (b.Width + 0.9)); return; }
        double s = ActualHeight / 134; d.PushTransform(new ScaleTransform(s, s));
        switch (_kind)
        {
            case DeviceKind.Altavoz: d.DrawGeometry(Shell, null, Speaker); d.DrawEllipse(Dark, null, new Point(60, 78), 24, 24); d.DrawEllipse(Key, null, new Point(60, 78), 8, 8); d.DrawEllipse(Dark, null, new Point(60, 32), 11, 11); break;
            case DeviceKind.Movil: d.DrawGeometry(Shell, null, Phone); d.DrawRoundedRectangle(Dark, null, new Rect(35, 10, 50, 102), 6, 6); break;
            default: d.DrawRoundedRectangle(Shell, null, new Rect(20, 24, 80, 80), 18, 18); d.DrawEllipse(Key, null, new Point(60, 64), 12, 12); break;
        }
        d.Pop();
    }
}

/// <summary>One of the pictures in Drawings.txt.</summary>
internal sealed class Drawing
{
    public double Width { get; private init; } public double Height { get; private init; }
    private readonly List<(char What, bool Twice, string Colour, Geometry Shape, Pen? Line)> _parts = new();
    private static readonly Dictionary<string, Brush> Colours = new() { ["shell"] = Theme.Down("#4F5E84", 0, "#263250", 1), ["white"] = Theme.Down("#F4F7FC", 0, "#AEBBD4", 1), ["dark"] = Theme.B("#2A3654"), ["key"] = Theme.B("#6C7BA0"), ["arc"] = Theme.B("#3E4C70"), ["shine"] = Theme.B("#66759B"), ["boom"] = Theme.B("#3E4C70"), ["state"] = Theme.Green };
    private static Brush Paint(string c) { if (!Colours.TryGetValue(c, out var b)) Colours[c] = b = Theme.B(c); return b; }
    public static readonly IReadOnlyDictionary<string, Drawing> All = Read();

    private static Dictionary<string, Drawing> Read()
    {
        var all = new Dictionary<string, Drawing>(); Drawing now = null!; using var r = new System.IO.StreamReader(typeof(Drawing).Assembly.GetManifestResourceStream("dibujos")!);
        static double N(string s) => double.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
        while (r.ReadLine() is { } l)
        {
            if (l.Trim() is not { Length: > 0 } t || t[0] == '#') continue; var p = t.Split(' ');
            if (p[0] == "=") { all[p[1]] = now = new Drawing { Width = N(p[2]), Height = N(p[3]) }; continue; }
            char what = p[0][^1]; Geometry g; Pen? pen = null;
            if (what == 'o') { g = new EllipseGeometry(new Point(N(p[2]), N(p[3])), N(p[4]), N(p[4])); g.Freeze(); } else g = Panorama.G(string.Join(" ", p.Skip(what == 's' ? 3 : 2)));
            if (what == 's') { pen = new Pen(Paint(p[1]), N(p[2])) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; pen.Freeze(); }
            now._parts.Add((what, p[0].Length == 2, p[1], g, pen));
        }
        return all;
    }

    public void Draw(DrawingContext d, bool on)
    {
        foreach (var x in _parts)
        {
            var fill = x.Line is not null ? null : x.Colour == "state" && !on ? Colours["key"] : Paint(x.Colour); d.DrawGeometry(fill, x.Line, x.Shape);
            if (x.Twice) { d.PushTransform(new MatrixTransform(-1, 0, 0, 1, Width, 0)); d.DrawGeometry(fill, x.Line, x.Shape); d.Pop(); }
        }
    }
}
