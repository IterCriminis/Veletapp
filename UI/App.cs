using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;
using Veletapp.Core;
using Veletapp.Devices;
using Forms = System.Windows.Forms;

namespace Veletapp
{
    internal static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            using var only = new Mutex(true, "Veletapp-una-sola", out bool first);
            using var show = new EventWaitHandle(false, EventResetMode.AutoReset, "Veletapp-mostrar");
            using var quit = new EventWaitHandle(false, EventResetMode.AutoReset, "Veletapp-cerrar");
            int order = Array.IndexOf(args, "--orden");
            if (order >= 0) { if (order + 1 < args.Length && !first) Scripts.SendOrder(args[order + 1], order + 2 < args.Length ? args[order + 2] : ""); return; }
            bool leave = Array.IndexOf(args, "--cerrar") >= 0;
            // The one before is still closing when a new version takes over.
            if (!first && Array.IndexOf(args, "--tras-actualizar") >= 0) try { first = only.WaitOne(20_000); } catch (AbandonedMutexException) { first = true; }
            if (!first) { (leave ? quit : show).Set(); return; }
            if (leave) return;
            Log.Start();
            AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write("[FALLO] " + e.ExceptionObject);
            new UI.App(show, quit, Array.IndexOf(args, "--oculta") >= 0).Run();
        }
    }
}

namespace Veletapp.UI
{
    /// <summary>Starts with Windows, for this user only.</summary>
    internal static class Autostart
    {
        private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static bool On
        {
            get { using var k = Registry.CurrentUser.OpenSubKey(Key); return k?.GetValue("Veletapp") is string s && s.Contains(Environment.ProcessPath ?? "?", StringComparison.OrdinalIgnoreCase); }
            set { using var k = Registry.CurrentUser.CreateSubKey(Key); if (value) k.SetValue("Veletapp", $"\"{Environment.ProcessPath}\" --oculta"); else k.DeleteValue("Veletapp", false); }
        }
    }

    internal sealed class App : Application
    {
        private readonly EventWaitHandle _show, _quit; private readonly bool _hidden; private Controller _c = null!; private MainWindow _w = null!; private Tray _tray = null!; private HwndSource _ears = null!;
        public bool Leaving { get; private set; }

        public App(EventWaitHandle show, EventWaitHandle quit, bool hidden)
        {
            _show = show; _quit = quit; _hidden = hidden; ShutdownMode = ShutdownMode.OnExplicitShutdown;
            DispatcherUnhandledException += (_, e) => { Log.Write("[Ventana] " + e.Exception); e.Handled = _w is not null; };
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            Theme.Apply(this); if (SystemParameters.PrimaryScreenHeight > 100) Lighting.Rim.Ratio = SystemParameters.PrimaryScreenWidth / SystemParameters.PrimaryScreenHeight;
            var cfg = Config.Load(); L.Use(cfg.Language); Keyboard.Legends.Use(cfg.Legends, cfg.Shape); _c = new Controller(cfg); _w = new MainWindow(_c); _tray = new Tray(_c, Open, Leave); _w.Tray = _tray.Draw;
            _c.OpenPage += p => Dispatcher.BeginInvoke(() => { _w.Go(p); Open(); });
            new Thread(() => { while (_show.WaitOne()) Dispatcher.BeginInvoke(Open); }) { IsBackground = true }.Start();
            new Thread(() => { _quit.WaitOne(); Dispatcher.BeginInvoke(Leave); }) { IsBackground = true }.Start();

            SystemEvents.SessionSwitch += (_, s) => { if (s.Reason == SessionSwitchReason.SessionLock) _c.Locked(true); else if (s.Reason == SessionSwitchReason.SessionUnlock) _c.Locked(false); };
            SystemEvents.SessionEnding += (_, _) => Dispatcher.Invoke(Leave);
            _ears = new HwndSource(new HwndSourceParameters("Veletapp avisos") { Width = 0, Height = 0, WindowStyle = 0 });
            _ears.AddHook(Hear); var display = new Guid("6fe69556-704a-47a0-8f24-c28d936fda47"); RegisterPowerSettingNotification(_ears.Handle, ref display, 0);

            if (!(_hidden && _c.Config.StartHidden)) Open();       // opened by hand: always show it
        }

        /// <summary>Windows tells when the screen goes off (0) or on.</summary>
        private IntPtr Hear(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool done)
        {
            if (msg == 0x218 && (int)w == 0x8013) _c.ScreenOff(Marshal.ReadInt32(l, 20) == 0);
            return IntPtr.Zero;
        }

        private void Open() { _w.Show(); if (_w.WindowState == WindowState.Minimized) _w.WindowState = WindowState.Normal; _w.Activate(); }

        /// <summary>Puts the new version in place, starts it and leaves.</summary>
        internal async void Update()
        {
            if (!await _c.Updates.Install()) return;
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, "--tras-actualizar") { UseShellExecute = false }); Leave();
        }

        private void Leave()
        {
            if (Leaving) return;
            Leaving = true; _tray.Dispose(); _w.Close(); _c.Dispose(); Shutdown();
        }

        [DllImport("user32.dll")] private static extern IntPtr RegisterPowerSettingNotification(IntPtr h, ref Guid g, int flags);
    }

    /// <summary>Veletapp's icon and one more per battery.</summary>
    internal sealed class Tray : IDisposable
    {
        private readonly Controller _c; private readonly Action _open, _leave; private readonly Forms.NotifyIcon _main; private readonly Dictionary<string, Forms.NotifyIcon> _icons = new(); private readonly Dictionary<string, string> _drawn = new();

        public Tray(Controller c, Action open, Action leave)
        {
            _c = c; _open = open; _leave = leave;
            using var s = Application.GetResourceStream(new Uri("pack://application:,,,/veletapp.ico"))!.Stream;
            _main = new Forms.NotifyIcon { Icon = new Icon(s, Forms.SystemInformation.SmallIconSize), Text = "Veletapp", Visible = true, ContextMenuStrip = new Forms.ContextMenuStrip() };
            _main.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) open(); };
            _main.ContextMenuStrip.Opening += (_, e) => { Menu(_main.ContextMenuStrip); e.Cancel = false; };
            c.Devices.Changed += () => Application.Current?.Dispatcher.BeginInvoke(Draw);
            c.Devices.Low += d => Application.Current?.Dispatcher.BeginInvoke(() => _main.ShowBalloonTip(5000, L.T("Batería baja"), L.T(d.Text), Forms.ToolTipIcon.Warning));
            c.Devices.Firmware.Found += r => Application.Current?.Dispatcher.BeginInvoke(() => _main.ShowBalloonTip(8000, L.T("Firmware nuevo"), L.T($"{r.Name}: {r.Latest}, tienes el {r.Version}. Está en Veletapp → Todos los aparatos."), Forms.ToolTipIcon.Info));
            c.Updates.Found += r => Application.Current?.Dispatcher.BeginInvoke(() => _main.ShowBalloonTip(8000, L.T("Veletapp " + r.Version), L.T("Hay una versión nueva. Puedes instalarla desde Ajustes."), Forms.ToolTipIcon.Info));
            c.Sound.NeedsTick += n => Application.Current?.Dispatcher.BeginInvoke(() => _main.ShowBalloonTip(8000, L.T("Auriculares nuevos"), L.T(n + ": márcalos una vez en Equalizer APO para que tengan ecualizador. Está en Veletapp → Auriculares."), Forms.ToolTipIcon.Info));
            Draw();
        }

        private void Menu(Forms.ContextMenuStrip m)
        {
            m.Items.Clear();
            foreach (var d in _c.Devices.States) m.Items.Add(new Forms.ToolStripMenuItem(L.T(d.Text)) { Enabled = false });
            if (_c.Devices.States.Count > 0) m.Items.Add(new Forms.ToolStripSeparator());
            var fx = new Forms.ToolStripMenuItem(L.T("Efecto")); m.Items.Add(fx);
            foreach (var (kind, name) in Controller.Effects)
                fx.DropDownItems.Add(new Forms.ToolStripMenuItem(L.T(name), null, (_, _) => { _c.Actions.Run(new KeyAction { Kind = ActionKind.Efecto, Value = kind.ToString() }); }) { Checked = _c.Active.Light.Effect == kind });
            var pr = new Forms.ToolStripMenuItem(L.T("Perfil")); m.Items.Add(pr);
            foreach (var p in _c.Config.Profiles) pr.DropDownItems.Add(new Forms.ToolStripMenuItem(p.Name, null, (_, _) => _c.Select(p)) { Checked = _c.Active == p });
            var so = new Forms.ToolStripMenuItem(L.T("Sonido")); m.Items.Add(so);
            foreach (var (id, name) in Sound.SoundPresets.All.Select(x => (x.Id, L.T(x.Name))).Prepend(("", L.T("Automático"))))
                so.DropDownItems.Add(new Forms.ToolStripMenuItem(name, null, (_, _) => _c.Actions.Run(new KeyAction { Kind = ActionKind.Sonido, Value = id })) { Checked = _c.Config.Sound.Fixed == id });
            m.Items.Add(new Forms.ToolStripSeparator()); m.Items.Add(L.T("Abrir Veletapp"), null, (_, _) => _open()); m.Items.Add(L.T("Salir"), null, (_, _) => _leave());
        }

        public void Draw()
        {
            var shown = new HashSet<string>();
            foreach (var d in _c.Devices.States)
            {
                if (!_c.Config.BatteryIcons || _c.Config.BatteryHidden.Contains(d.Id)) continue;
                shown.Add(d.Id);
                if (!_icons.TryGetValue(d.Id, out var i))
                {
                    _icons[d.Id] = i = new Forms.NotifyIcon();
                    string page = d.Id == "Raton" ? "raton" : d.Id == "Auriculares" ? "sonido" : "baterias"; i.MouseClick += (_, _) => { _open(); (Application.Current.MainWindow as MainWindow)?.Go(page); };
                }
                string key = $"{d.Percent}/{d.Charging}/{d.Online}/{_c.Config.BatteryNumbers}";
                if (_drawn.GetValueOrDefault(d.Id) != key)
                {
                    _drawn[d.Id] = key; var old = i.Icon; i.Icon = Picture(d, _c.Config.BatteryNumbers); if (old is not null) { DestroyIcon(old.Handle); old.Dispose(); }
                }
                string t = L.T(d.Text); i.Text = t.Length > 127 ? t[..127] : t; i.Visible = true;
            }
            foreach (var (id, i) in _icons) if (!shown.Contains(id)) i.Visible = false;
        }

        /// <summary>The device's outline filling up like a glass, or its number over a coloured bar.</summary>
        private static Icon Picture(DeviceState d, bool number)
        {
            int s = Math.Max(16, Forms.SystemInformation.SmallIconSize.Width); float u = s / 16f;
            using var b = new Bitmap(s, s); using var g = Graphics.FromImage(b); g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            var full = !d.Online ? Color.FromArgb(140, 150, 158) : d.Percent <= 20 && !d.Charging ? Color.FromArgb(232, 58, 52) : Color.FromArgb(46, 190, 110); var empty = Color.FromArgb(90, 130, 142, 150);
            using var shape = Outline(d.Kind, u);
            if (!number || d.Rough)
            {
                using (var e = new SolidBrush(empty)) g.FillPath(e, shape);
                float top = s - s * d.Percent / 100f; g.SetClip(new RectangleF(0, top, s, s)); using (var f = new SolidBrush(full)) g.FillPath(f, shape); g.ResetClip();
            }
            else
            {
                // Mouse on a green or red tile, headset on a ring: told apart at a glance even with the same number.
                using var f = new SolidBrush(full); using var ink = new SolidBrush(Color.White);
                if (d.Kind == DeviceKind.Raton) { using var p = new GraphicsPath(); p.AddArc(2 * u, 0, 12 * u, 12 * u, 180, 180); p.AddArc(2 * u, 4 * u, 12 * u, 12 * u, 0, 180); p.CloseFigure(); g.FillPath(f, p); }
                else if (d.Kind != DeviceKind.Auriculares) { g.FillPath(f, shape); }
                else { using var pen = new Pen(full, 2 * u); g.DrawArc(pen, 1.5f * u, 1 * u, 13 * u, 13 * u, 180, 180); g.FillRectangle(f, 0.2f * u, 6.5f * u, 2.6f * u, 7 * u); g.FillRectangle(f, 13.2f * u, 6.5f * u, 2.6f * u, 7 * u); }
                using var font = new Font("Segoe UI", (d.Percent >= 100 ? 6f : 8.5f) * u, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel);
                using var mid = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(d.Percent.ToString(), font, d.Kind != DeviceKind.Auriculares || !Light ? ink : Brushes.Black, new RectangleF(-2 * u, (d.Kind == DeviceKind.Auriculares ? 2 : 0.5f) * u, s + 4 * u, s), mid);
            }
            return Icon.FromHandle(b.GetHicon());
        }

        private static GraphicsPath Outline(DeviceKind k, float u)
        {
            var p = new GraphicsPath { FillMode = FillMode.Winding };
            if (k == DeviceKind.Raton) { p.AddArc(3.5f * u, 0.5f * u, 9 * u, 9 * u, 180, 180); p.AddArc(3.5f * u, 6.5f * u, 9 * u, 9 * u, 0, 180); p.CloseFigure(); }
            else if (k == DeviceKind.Mando) { p.AddRectangle(new RectangleF(3.5f * u, 3 * u, 9 * u, 8 * u)); p.AddEllipse(0, 3 * u, 7.5f * u, 8 * u); p.AddEllipse(8.5f * u, 3 * u, 7.5f * u, 8 * u); p.AddEllipse(0, 7 * u, 5 * u, 7.5f * u); p.AddEllipse(11 * u, 7 * u, 5 * u, 7.5f * u); }
            else if (k == DeviceKind.Teclado) p.AddRectangle(new RectangleF(0, 3 * u, 16 * u, 10 * u));
            else if (k == DeviceKind.Movil) p.AddRectangle(new RectangleF(2.5f * u, 0, 11 * u, 16 * u));
            else if (k is DeviceKind.Altavoz or DeviceKind.Otro) p.AddEllipse(0.5f * u, 0.5f * u, 15 * u, 15 * u);
            else
            {
                using var band = new GraphicsPath(); band.AddArc(2 * u, 1.5f * u, 12 * u, 12 * u, 180, 180); using var pen = new Pen(Color.Black, 2 * u); band.Widen(pen); p.AddPath(band, false);
                p.AddRectangle(new RectangleF(0.5f * u, 7.5f * u, 4 * u, 7.5f * u)); p.AddRectangle(new RectangleF(11.5f * u, 7.5f * u, 4 * u, 7.5f * u));
            }
            return p;
        }

        /// <summary>Whether the taskbar is light.</summary>
        private static bool Light { get { using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"); return k?.GetValue("SystemUsesLightTheme") is 1; } }

        public void Dispose() { _main.Visible = false; _main.Dispose(); foreach (var i in _icons.Values) { i.Visible = false; i.Dispose(); } }
        [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr h);
    }
}
