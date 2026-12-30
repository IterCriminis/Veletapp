using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Veletapp.Core;
using Veletapp.Keyboard;

namespace Veletapp.UI;

/// <summary>The keyboard as it looks right now. With <see cref="Pick"/> set, keys can be chosen.</summary>
internal sealed class KeyboardView : FrameworkElement
{
    private readonly Controller _c; private IReadOnlyList<PhysicalKey> _keys = Array.Empty<PhysicalKey>(); private (bool Right, bool Pad, bool Dial, bool DialRight, int Edition) _build;
    private readonly Dictionary<(int, bool), FormattedText> _labels = new(); private double _labelScale;
    private static readonly Brush Body = Theme.B("#0D1322");
    private static readonly Pen Selected = Pen("#FFFFFF", 2.5), Hover = Pen("#9AA7C2", 1.5), Outline = Pen("#33415F", 1);
    private PhysicalKey? _hover;

    public Action<int>? Pick;
    public int? Chosen;

    private static Pen Pen(string c, double w) { var p = new Pen(Theme.B(c), w); p.Freeze(); return p; }

    public KeyboardView(Controller c) { _c = c; Assemble(); Focusable = false; ClipToBounds = true; }

    /// <summary>Takes the keyboard's own word for what is plugged into it. Call before redrawing.</summary>
    public void Tick() { if (_build != Now || _spec != Other()) { Assemble(); InvalidateMeasure(); } InvalidateVisual(); }
    private (bool, bool, bool, bool, int) Now => (_c.Config.PadOnRight, _c.HasPad, _c.HasDial, _c.DialOnRight, KeyMap.Edition);
    private BoardShape? _shape; private string? _spec;
    /// <summary>What the keyboard on the desk is like when it isn't the Everest, or null.</summary>
    private string? Other() => _c.Config.HadEverest && _c.Connected || _c.Devices.Gadgets.FirstOrDefault(g => g.Kind == Devices.DeviceKind.Teclado) is not { } g ? null : _c.Config.Looks.TryGetValue(g.Name, out var own) ? own : BoardShape.SpecOf(g.Name);
    /// <summary>How wide it is next to an Everest Max with everything on.</summary>
    public double Share => _shape is null ? 1 : Math.Clamp((_shape.Width + 2 * Pad) / (KeyMap.Width + 2 * Pad), 0.45, 1.1);

    private void Assemble() { _build = Now; _spec = Other(); _shape = _spec is null ? null : BoardShape.Of(_spec); _labels.Clear(); if (_shape is not null) { _keys = _shape.Keys; return; } _keys = _build.Pad ? KeyMap.Board(_build.Right) : KeyMap.Board(true).Where(k => !k.Numpad).ToList(); }

    // In key units. The dial's module sits behind the top edge, over the main block.
    private const double Pad = 0.45, DockWidth = 5.2, DockRise = 1.55;
    private bool Dial => _build.Dial && _shape is null;
    private double Top => Dial ? DockRise : 0;
    private double Wide => _shape is { } s ? s.Width + 2 * Pad : (_build.Pad ? KeyMap.Width : KeyMap.MainWidth) + 2 * Pad;
    private double MainLeft => Pad + (_build.Pad && !_build.Right ? KeyMap.PadWidth + KeyMap.Gap : 0);
    private double Unit => ActualWidth / Wide;
    protected override Size MeasureOverride(Size s)
    {
        double w = double.IsInfinity(s.Width) ? 900 : s.Width, k = ((_shape?.Height ?? KeyMap.Height) + 2 * Pad + Top) / Wide, h = w * k;
        if (h > s.Height) { w *= s.Height / h; h = s.Height; }
        return new Size(w, h);
    }

    /// <summary>After changing language.</summary>
    public void Again() { _labels.Clear(); InvalidateVisual(); }

    private IEnumerable<PhysicalKey> Displays()
    {
        if (!_build.Pad || _shape is not null) yield break; double x = _build.Right ? KeyMap.Width - 4 : 0;
        for (int i = 0; i < 4; i++) yield return new PhysicalKey(KeyMap.Display1 + i, "D" + (i + 1), "", x + i, 0, 1, 1, -1, 0, 0, true);
    }

    // ---- the dial's module ---------------------------------------------------------------------

    private double DockLeft => _build.DialRight ? MainLeft + KeyMap.MainWidth - DockWidth - 0.35 : MainLeft + 0.35;
    private Point DialAt => new((DockLeft + DockWidth - 1.1) * Unit, 0.98 * Unit);
    private double DialSize => 0.9 * Unit;
    private static readonly Brush Metal = Theme.Down("#33415F", 0, "#1A2338", 1), Knob = Theme.Down("#5C6B92", 0, "#2A3654", 1), Glass = Theme.B("#05080F");
    private System.Windows.Media.Imaging.BitmapImage? _dialPicture; private DateTime _dialRead;

    private void DrawDock(DrawingContext d, double u)
    {
        d.DrawRoundedRectangle(Metal, Outline, new Rect(DockLeft * u, 0.16 * u, DockWidth * u, (DockRise + 0.8) * u), u * 0.5, u * 0.5);
        for (int i = 0; i < 4; i++) d.DrawEllipse(Knob, null, new Point((DockLeft + 0.62 + i * 0.68) * u, 0.8 * u), u * 0.21, u * 0.21);
    }

    /// <summary>The dial with what its screen saver shows: the time, or the person's picture.</summary>
    private void DrawDial(DrawingContext d, double u)
    {
        var at = DialAt; double r = DialSize; bool chosen = Chosen is KeyMap.DialLeft or KeyMap.DialRight, hover = Pick is not null && _onDial;
        d.DrawEllipse(Knob, chosen ? Selected : hover ? Hover : null, at, r, r); d.DrawEllipse(Glass, new Pen(Theme.B(Ring), u * 0.07), at, r * 0.76, r * 0.76);
        if (DateTime.Now - _dialRead > TimeSpan.FromSeconds(5)) { _dialRead = DateTime.Now; _dialPicture = _c.Config.Dial.SaverShows == "imagen" ? MainWindow.Stored(_c.Config.Dial.Pictures[4]) : null; }
        if (_dialPicture is { } p) { d.PushClip(new EllipseGeometry(at, r * 0.72, r * 0.72)); double s = r * 1.44 / Math.Min(p.Width, p.Height); d.DrawImage(p, new Rect(at.X - p.Width * s / 2, at.Y - p.Height * s / 2, p.Width * s, p.Height * s)); d.Pop(); return; }
        var t = new FormattedText(DateTime.Now.ToString(_c.Config.Clock12 ? "h:mm" : "H:mm"), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(Theme.Display, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), Math.Max(5, u * 0.46), Theme.Ink, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        d.DrawText(t, new Point(at.X - t.Width / 2, at.Y - t.Height / 2));
    }
    private string Ring => Lighting.Rgb.TryParse(_c.Config.Dial.Color, out _) ? "#" + _c.Config.Dial.Color.Trim().TrimStart('#') : "#4CC38A";
    private bool _onDial; private bool OverDial(Point p) => Dial && (p - DialAt).Length <= DialSize;

    private int _tile;
    private void DrawPart(DrawingContext d, Part p, double u)
    {
        double g = u * 0.055; var r = new Rect((p.X + Pad) * u + g, (p.Y + Pad) * u + g, Math.Max(1, p.W * u - 2 * g), Math.Max(1, p.H * u - 2 * g)); var mid = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
        switch (p.Kind)
        {
            case PartKind.Knob: d.DrawEllipse(Knob, Outline, mid, r.Width / 2, r.Width / 2); d.DrawEllipse(Metal, null, mid, r.Width * 0.34, r.Width * 0.34); break;
            case PartKind.Roller: d.DrawRoundedRectangle(Knob, Outline, r, r.Height * 0.3, r.Height * 0.3); for (int i = 1; i < 6; i++) d.DrawRectangle(Metal, null, new Rect(r.X + r.Width * i / 6 - u * 0.02, r.Y + r.Height * 0.15, u * 0.04, r.Height * 0.7)); break;
            case PartKind.Button: d.DrawRoundedRectangle(Metal, Outline, r, r.Height * 0.3, r.Height * 0.3); break;
            default:
                d.DrawRoundedRectangle(Glass, Outline, r, u * 0.15, u * 0.15); var c = _c.Config.Deck; int at = p.Kind == PartKind.Tile ? _tile++ % Devices.GalleonDeck.Keys : Devices.GalleonDeck.Keys; bool deck = _shape!.Parts.Any(x => x.Kind == PartKind.Tile);
                string file = deck ? at < 12 || c.Shows == "imagen" ? c.Pictures[at] ?? "" : "" : c.Vanguard;
                if (file != "" && Shown(file) is { } img) { d.PushClip(new RectangleGeometry(r, u * 0.15, u * 0.15)); double s = Math.Max(r.Width / img.Width, r.Height / img.Height); d.DrawImage(img, new Rect(mid.X - img.Width * s / 2, mid.Y - img.Height * s / 2, img.Width * s, img.Height * s)); d.Pop(); }
                else if (p.Kind == PartKind.Screen) { var t = new FormattedText(DateTime.Now.ToString(_c.Config.Clock12 ? "h:mm" : "H:mm"), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(Theme.Display, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), Math.Max(4, Math.Min(r.Height * 0.5, r.Width * 0.3)), Theme.Ink, VisualTreeHelper.GetDpi(this).PixelsPerDip); d.DrawText(t, new Point(mid.X - t.Width / 2, mid.Y - t.Height / 2)); }
                break;
        }
    }
    private readonly Dictionary<string, System.Windows.Media.Imaging.BitmapImage?> _files = new();
    private System.Windows.Media.Imaging.BitmapImage? Shown(string file) { if (_files.TryGetValue(file, out var b)) return b; if (_files.Count > 40) _files.Clear(); return _files[file] = MainWindow.Stored(file); }

    private Rect Place(PhysicalKey k) { double u = Unit, g = u * 0.055; return new Rect((k.X + Pad) * u + g, (k.Y + Pad + Top) * u + g, Math.Max(1, k.W * u - 2 * g), Math.Max(1, k.H * u - 2 * g)); }

    protected override void OnRender(DrawingContext d)
    {
        double u = Unit; if (u <= 1) return;
        if (Math.Abs(u - _labelScale) > 0.01) { _labels.Clear(); _labelScale = u; }
        if (Dial) DrawDock(d, u);
        d.DrawRoundedRectangle(Body, Outline, new Rect(0.5, Top * u + 0.5, ActualWidth - 1, Math.Max(1, ActualHeight - Top * u - 1)), u * 0.42, u * 0.42);
        if (Dial) DrawDial(d, u); if (_shape is { } with) foreach (var p in with.Parts) DrawPart(d, p, u);
        _tile = 0; var frame = _c.Lights.Frame; double level = 0.25 + 0.75 * _c.Config.Brightness / 100.0;
        foreach (var k in _keys.Concat(Displays()))
        {
            int rgb = k.Led >= 0 ? Lighting.Rgb.Scale(frame[k.Led], level) : 0;
            // LEDs shine through the legend and around the cap; a flat fill in that colour reads the same at this size.
            int fill = Lighting.Rgb.Lerp(0x2A3654, rgb, k.Led >= 0 ? 0.92 : 0);
            bool dark = 0.3 * ((fill >> 16) & 255) + 0.59 * ((fill >> 8) & 255) + 0.11 * (fill & 255) < 140;
            var r = Place(k); double round = u * 0.15;
            d.DrawRoundedRectangle(Theme.B(fill), k.Id == Chosen ? Selected : k == _hover && Pick is not null ? Hover : null, r, round, round);
            if (k.Led < 0 && k.Id is >= KeyMap.Display1 and < KeyMap.Display1 + 4 && Picture(k.Id - KeyMap.Display1) is { } img)
            { d.PushClip(new RectangleGeometry(r, round, round)); d.DrawImage(img, r); d.Pop(); if (k.Id == Chosen) d.DrawRoundedRectangle(null, Selected, r, round, round); continue; }
            var t = Label(k, dark, u);
            d.DrawText(t, new Point(r.X + (r.Width - t.Width) / 2, r.Y + (r.Height - t.Height) / 2));
            if (Pick is not null && _c.ActionFor(k.Id) is not null) d.DrawEllipse(dark ? Theme.Green : Theme.Night, null, new Point(r.Right - u * 0.14, r.Y + u * 0.14), u * 0.06, u * 0.06);
        }
    }

    private FormattedText Label(PhysicalKey k, bool dark, double u)
    {
        if (_labels.TryGetValue((k.Id < 0 ? -1000 - k.Label.GetHashCode() % 100000 : k.Id, dark), out var t)) return t;
        string cap = L.Cap(k.Label); double size = cap.Length <= 1 ? u * 0.34 : cap.Length <= 3 ? u * 0.27 : u * 0.22;
        t = new FormattedText(cap, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
            Math.Max(5, size), dark ? Theme.B("#D5DEE4") : Theme.Night, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        return _labels[(k.Id < 0 ? -1000 - k.Label.GetHashCode() % 100000 : k.Id, dark)] = t;
    }

    private readonly System.Windows.Media.Imaging.BitmapImage?[] _pictures = new System.Windows.Media.Imaging.BitmapImage?[4]; private readonly DateTime[] _read = new DateTime[4];
    private ImageSource? Picture(int i)
    {
        if (_c.Config.Dial.Pictures[i] is not { Length: > 0 } n) return null;
        if (DateTime.Now - _read[i] > TimeSpan.FromSeconds(5)) { _read[i] = DateTime.Now; _pictures[i] = MainWindow.Stored(n); }
        return _pictures[i];
    }

    private PhysicalKey? At(Point p) => _keys.Concat(Displays()).FirstOrDefault(k => Place(k).Contains(p));
    protected override void OnMouseMove(MouseEventArgs e)
    {
        var k = Pick is null ? null : At(e.GetPosition(this));
        bool dial = Pick is not null && OverDial(e.GetPosition(this)); if (dial != _onDial) { _onDial = dial; Cursor = dial ? Cursors.Hand : Cursors.Arrow; InvalidateVisual(); }
        if (dial) k = null;
        if (k?.Id != _hover?.Id) { _hover = k; Cursor = k is null && !dial ? Cursors.Arrow : Cursors.Hand; InvalidateVisual(); }
    }
    protected override void OnMouseLeave(MouseEventArgs e) { _hover = null; _onDial = false; InvalidateVisual(); }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) 
    {
        var p = e.GetPosition(this); if (Pick is null) return;
        if (OverDial(p)) Pick(p.X < DialAt.X ? KeyMap.DialLeft : KeyMap.DialRight); else if (At(p) is { } k) Pick(k.Id);
    }
}
