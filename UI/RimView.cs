using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Veletapp.Core;
using Veletapp.Lighting;

namespace Veletapp.UI;

/// <summary>The monitor with a strip around it, in the colours it has right now. Its two ends are dragged.</summary>
internal sealed class RimView : FrameworkElement
{
    private const double Room = 34;
    private readonly Controller _c; private readonly SmartLight _l; private readonly Action _changed; private int _drag; private int _over;
    private static readonly Brush Case = Theme.B("#0D1322"); private static readonly Pen Edge = Pen("#33415F", 1.5), Bare = Pen("#2A3654", 6), White = Pen("#FFFFFF", 2.5);
    private static Pen Pen(string c, double w) { var p = new Pen(Theme.B(c), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; p.Freeze(); return p; }

    public RimView(Controller c, SmartLight l, Action changed) { _c = c; _l = l; _changed = changed; Width = 470; Height = (Width - 2 * Room) / Rim.Ratio + 2 * Room; Height = Math.Min(Height, 330); Focusable = false; }

    private Rect Screen => new(Room, Room, Math.Max(10, ActualWidth - 2 * Room), Math.Max(10, ActualHeight - 2 * Room));
    private Point Spot(double t, double away = 13) { var s = Screen; s.Inflate(away, away); var (x, y) = Rim.At(t); return new Point(s.X + x * s.Width, s.Y + y * s.Height); }

    protected override void OnRender(DrawingContext d)
    {
        d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight)); var s = Screen; var grid = _c.RoomPicture();
        d.DrawRoundedRectangle(Case, Edge, s, 8, 8);
        // What is on the screen, softly.
        d.PushClip(new RectangleGeometry(s, 8, 8)); d.PushOpacity(0.55); double cw = s.Width / Rim.W, ch = s.Height / Rim.H;
        for (int i = 0; i < grid.Length; i++) d.DrawRectangle(Theme.B(grid[i]), null, new Rect(s.X + i % Rim.W * cw, s.Y + i / Rim.W * ch, cw + 0.6, ch + 0.6));
        d.Pop(); d.Pop();

        for (int i = 0; i < 100; i++) d.DrawLine(Bare, Spot(i / 100.0), Spot((i + 1) / 100.0));
        double len = Rim.Length(_l.From, _l.To, _l.Reverse), way = _l.Reverse ? -1 : 1; int parts = Math.Max(1, _l.Parts), steps = Math.Max(60, parts * 3); var c = Rim.Strip(grid, _l.From, _l.To, _l.Reverse, parts);
        for (int i = 0; i < steps; i++)
        {
            int v = c[Math.Min(parts - 1, i * parts / steps)]; v = Rgb.Lerp(0x3E4C70, v, 0.9); var pen = new Pen(Theme.B(v), 9) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            d.DrawLine(pen, Spot(_l.From + way * len * i / steps), Spot(_l.From + way * len * (i + 1) / steps));
        }
        // Which way it runs.
        for (int i = 1; i < 6; i++)
        {
            double t = _l.From + way * len * i / 6; var p = Spot(t); var n = Spot(t + way * 0.004); var v = n - p; if (v.Length < 0.01) continue; v.Normalize(); var side = new Vector(-v.Y, v.X); var a = p - v * 4;
            d.DrawLine(White, a + side * 4, p + v); d.DrawLine(White, a - side * 4, p + v);
        }
        End(_l.To, Theme.Red, 2); End(_l.From, Theme.Green, 1);
        void End(double t, Brush b, int which) => d.DrawEllipse(b, White, Spot(t), _over == which || _drag == which ? 12 : 10, _over == which || _drag == which ? 12 : 10);
    }

    private int At(Point p) => (p - Spot(_l.From)).Length < 18 ? 1 : (p - Spot(_l.To)).Length < 18 ? 2 : 0;
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        var p = e.GetPosition(this); _drag = At(p);
        // Pressing elsewhere on the edge brings the nearest end.
        if (_drag == 0) _drag = (p - Spot(_l.From)).Length <= (p - Spot(_l.To)).Length ? 1 : 2;
        CaptureMouse(); Move(p); e.Handled = true;
    }
    protected override void OnMouseMove(MouseEventArgs e) { var p = e.GetPosition(this); if (_drag != 0) Move(p); else { int o = At(p); if (o != _over) { _over = o; InvalidateVisual(); } Cursor = o != 0 ? Cursors.Hand : Cursors.Arrow; } }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (_drag == 0) return; _drag = 0; ReleaseMouseCapture(); _changed(); }
    protected override void OnMouseLeave(MouseEventArgs e) { _over = 0; InvalidateVisual(); }

    private void Move(Point p)
    {
        var s = Screen; double t = Rim.Nearest((p.X - s.X) / s.Width, (p.Y - s.Y) / s.Height);
        foreach (double corner in new[] { 0, Rim.TopRight, Rim.BottomRight, Rim.BottomLeft, 1 }) if (Math.Abs(t - corner) < 0.012) t = Rim.Wrap(corner);       // corners are easy to hit
        if (_drag == 1) _l.From = t; else _l.To = t; InvalidateVisual();
    }
}
