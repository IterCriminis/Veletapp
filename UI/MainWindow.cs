using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Veletapp.Core;

namespace Veletapp.UI;

internal sealed partial class MainWindow : Window
{
    private readonly Controller _c; private readonly KeyboardView _keys; private readonly Border _hero; private readonly StackPanel _page = new();
    private readonly Dictionary<string, Button> _nav = new(); private string _at = ""; private readonly TextBlock _status, _title, _subtitle; private readonly System.Windows.Shapes.Ellipse _dot;
    private readonly StackPanel _batteries = new(); private readonly DispatcherTimer _timer; private readonly ScrollViewer _scroll;
    /// <summary>Refreshes the figures shown on the current page, twice a second.</summary>
    private Action? _live; private readonly StackPanel _warning = new(); private string _warned = "";

    private readonly Panorama _scene; private readonly List<UIElement> _alive = new();

    /// <summary>Pages by group; an empty group name keeps the first apart.</summary>
    private static readonly (string Group, string Id, string Name, string Note)[] Pages =
    {
        ("", "inicio", "Inicio", ""),
        ("Teclado", "luces", "Luces", "Lo que ves es lo que muestra tu teclado ahora mismo."),
        ("Teclado", "teclas", "Teclas", "Elige una tecla del dibujo, o púlsala en el teclado, y dile qué debe hacer."),
        ("Teclado", "dial", "Dial y pantallas", "Lo que enseñan las pantallas del teclado y lo que hace el dial."),
        ("Aparatos", "raton", "Ratón", "Sensibilidad, frecuencia y botones."),
        ("Aparatos", "sonido", "Auriculares", "El sonido de cada juego, en los auriculares que conectes."),
        ("Aparatos", "aparatos", "Todos los aparatos", "Lo que hay conectado y cómo se comportan sus luces."),
        ("Aparatos", "baterias", "Baterías", "Todo lo que va a pilas o batería."),
        ("Entorno", "perfiles", "Perfiles", "Luces, teclas, sonido y ratón distintos para cada juego o programa."),
        ("Entorno", "juegos", "Juegos", "Vida, munición, maná o la bomba, en las luces del teclado."),
        ("Entorno", "casa", "Lámparas", "Luces de la habitación que siguen la imagen por la red de casa."),
        ("Entorno", "extras", "Conexiones", "Stream Deck, OBS, Discord y OpenRGB."),
        ("Entorno", "ajustes", "Ajustes", "Cómo se comporta Veletapp."),
    };

    public MainWindow(Controller c)
    {
        _c = c; Title = "Veletapp"; Width = 1240; Height = 860; MinWidth = 1080; MinHeight = 680; Background = Theme.Night; Foreground = Theme.Ink;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 13.5; WindowStartupLocation = WindowStartupLocation.CenterScreen; UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        Icon = BitmapFrame.Create(new Uri("pack://application:,,,/veletapp.ico"));
        System.Windows.Shell.WindowChrome.SetWindowChrome(this, new System.Windows.Shell.WindowChrome { CaptionHeight = 34, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0, 0, 0, 1), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });

        var root = new Grid(); root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(216) }); root.ColumnDefinitions.Add(new ColumnDefinition());

        // ---- sidebar
        var side = new DockPanel { Margin = new Thickness(14, 20, 14, 16) };
        var logo = Theme.Row(new Image { Source = BiggestIcon(), Width = 32, Height = 32, Margin = new Thickness(8, 0, 11, 0) }, Theme.Text("Veletapp", 20, weight: FontWeights.SemiBold));
        logo.Margin = new Thickness(0, 0, 0, 18); DockPanel.SetDock(logo, Dock.Top); side.Children.Add(logo);
        _dot = new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Margin = new Thickness(12, 6, 9, 0), VerticalAlignment = VerticalAlignment.Top };
        _status = Theme.Text("", 12, Theme.Dim); _status.Width = 156; _status.VerticalAlignment = VerticalAlignment.Top;
        var foot = Theme.Column(_batteries, Theme.With(Theme.Row(_dot, _status), x => x.Margin = new Thickness(0, 10, 0, 0))); foot.Margin = new Thickness(0, 10, 0, 0); DockPanel.SetDock(foot, Dock.Bottom); side.Children.Add(foot);
        var nav = new StackPanel(); string group = "";
        foreach (var p in Pages)
        {
            if (p.Group != group) { group = p.Group; nav.Children.Add(Theme.With(Theme.Text(group, 12, Theme.Faint, wrap: false), t => t.Margin = new Thickness(12, 14, 0, 5))); }
            var b = new Button { Background = Theme.Clear, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 7, 10, 8), Margin = new Thickness(0, 0, 0, 1), Content = Theme.Text(p.Name, 14, Theme.Dim, FontWeights.SemiBold, false) };
            Theme.Name(b, p.Name);
            b.Click += (_, _) => Go(p.Id); _nav[p.Id] = b; nav.Children.Add(b);
        }
        side.Children.Add(new ScrollViewer { Content = nav, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false });
        root.Children.Add(new Border { Background = Theme.Side, Child = side });

        // ---- content
        _title = Theme.Text("", 38, weight: FontWeights.SemiBold); _subtitle = Theme.Text("", 15, Theme.B("#C3CCDF")); _subtitle.Margin = new Thickness(1, 3, 0, 26);
        _keys = new KeyboardView(c); var halo = new Halo(c) { Margin = new Thickness(-50, -40, -50, -40) }; var board = new Grid { MaxHeight = 330, HorizontalAlignment = HorizontalAlignment.Left }; board.Children.Add(halo); board.Children.Add(_keys); _hero = new Border { Child = board, Margin = new Thickness(0, 8, 0, 40), Tag = halo };
        var all = Theme.Column(_title, _subtitle, _warning, _hero, _page); all.Margin = new Thickness(40, 34, 40, 26); all.MaxWidth = 1080; all.HorizontalAlignment = HorizontalAlignment.Left; all.SetBinding(WidthProperty, new System.Windows.Data.Binding("ViewportWidth") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(ScrollViewer), 1), Converter = new Less(80) });
        _scene = new Panorama(c) { Height = 330, VerticalAlignment = VerticalAlignment.Top };
        var sheet = new Grid(); sheet.Children.Add(_scene); sheet.Children.Add(all);
        _scroll = new ScrollViewer { Content = sheet, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }; Grid.SetColumn(_scroll, 1);
        _scroll.Loaded += (_, _) => { if (_scroll.Template.FindName("PART_VerticalScrollBar", _scroll) is FrameworkElement bar) bar.Margin = new Thickness(0, 38, 2, 6); };
        root.Children.Add(_scroll);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top }; Grid.SetColumn(buttons, 1);
        foreach (var (glyph, name, act) in new (string, string, Action)[] { ("\uE921", "Minimizar", () => WindowState = WindowState.Minimized), ("\uE922", "Maximizar", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized), ("\uE8BB", "Cerrar", Close) })
        {
            var b = new Button { Style = (Style)Application.Current.FindResource("Chrome"), Content = Theme.Icon(glyph, 10) }; Theme.Name(b, name); System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(b, true); b.Click += (_, _) => act(); buttons.Children.Add(b);
        }
        root.Children.Add(buttons);
        Content = root; StateChanged += (_, _) => root.Margin = new Thickness(WindowState == WindowState.Maximized ? 7 : 0);       // maximized windows hang over the edge

        SourceInitialized += (_, _) => { int dark = 1; DwmSetWindowAttribute(new System.Windows.Interop.WindowInteropHelper(this).Handle, 20, ref dark, 4); };
        c.Changed += Refresh; c.Devices.Changed += Refresh; c.Room.Changed += Refresh; c.Updates.Changed += () => Dispatcher.BeginInvoke(() => { if (_at is "ajustes" or "inicio") { double y = _scroll.VerticalOffset; Go(_at); Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => _scroll.ScrollToVerticalOffset(y)); } }); c.KeyPressed += id => Dispatcher.BeginInvoke(() => { if (_at == "teclas" && !_c.Recording) PickKey(id); });
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(50) };
        int n = 0; _timer.Tick += (_, _) => { if (_hero.Visibility == Visibility.Visible) { _keys.Tick(); if (n % 2 == 0) halo.InvalidateVisual(); } foreach (var a in _alive) if (a is KeyboardView k) k.Tick(); else if (n % 2 == 0) a.InvalidateVisual(); if (++n % 10 == 0) { ShowStatus(); _live?.Invoke(); } };
        IsVisibleChanged += (_, _) => { if (IsVisible) _timer.Start(); else _timer.Stop(); };        // hidden = no work
        Closing += (_, e) => { if (!((App)Application.Current).Leaving) { e.Cancel = true; Hide(); } };
        Go(c.Config.Welcomed ? "inicio" : "bienvenida"); ShowStatus(); ShowBatteries();
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr h, int what, ref int value, int size);

    internal static ImageSource BiggestIcon()
        => new IconBitmapDecoder(new Uri("pack://application:,,,/veletapp.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.OrderByDescending(f => f.PixelWidth).First();

    // ---- back and forward ----------------------------------------------------------------------

    private readonly Stack<string> _back = new(), _forward = new(); private readonly Dictionary<string, double> _places = new(); private bool _travelling;

    /// <summary>The page before, or the one after going back, where it was left.</summary>
    private void Travel(Stack<string> from, Stack<string> to)
    {
        if (from.Count == 0) return; to.Push(_at); string id = from.Pop(); _travelling = true;
        try { Go(id); } finally { _travelling = false; }
        double y = _places.GetValueOrDefault(id); if (y > 0) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => _scroll.ScrollToVerticalOffset(y));
    }

    /// <summary>The mouse's side buttons, wherever the pointer is.</summary>
    protected override void OnPreviewMouseDown(System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ChangedButton == System.Windows.Input.MouseButton.XButton1) { Travel(_back, _forward); e.Handled = true; }
        else if (e.ChangedButton == System.Windows.Input.MouseButton.XButton2) { Travel(_forward, _back); e.Handled = true; }
        base.OnPreviewMouseDown(e);
    }

    protected override void OnPreviewKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        bool alt = System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Alt; var k = e.Key == System.Windows.Input.Key.System ? e.SystemKey : e.Key;
        if (!_c.Recording && (alt && k == System.Windows.Input.Key.Left || k == System.Windows.Input.Key.BrowserBack)) { Travel(_back, _forward); e.Handled = true; }
        else if (!_c.Recording && (alt && k == System.Windows.Input.Key.Right || k == System.Windows.Input.Key.BrowserForward)) { Travel(_forward, _back); e.Handled = true; }
        base.OnPreviewKeyDown(e);
    }

    /// <summary>Pages that only make sense with a Mountain Everest.</summary>
    private static readonly string[] OnlyEverest = { "teclas", "dial" };

    public void Go(string id)
    {
        if (id == "dispositivos") id = "aparatos";
        if (id == "bienvenida") { WelcomePage(); return; }
        if (!_nav.ContainsKey(id)) id = "inicio";
        bool moved = _at != id; if (moved) { if (_at != "") { _places[_at] = _scroll.VerticalOffset; if (!_travelling) { _back.Push(_at); _forward.Clear(); } } _scroll.ScrollToTop(); }
        _at = id; _live = null; _alive.Clear(); _keys.Pick = null; _keys.Chosen = null; _page.Children.Clear();
        var p = Pages.First(x => x.Id == id); _title.Text = p.Name; _subtitle.Text = p.Note;
        foreach (var (k, b) in _nav) { b.Background = k == id ? Theme.Ink : Theme.Clear; ((TextBlock)b.Content).Foreground = k == id ? Theme.Night : Theme.Dim; }
        _scene.Visibility = id == "inicio" ? Visibility.Visible : Visibility.Collapsed;
        _hero.Visibility = id is "luces" or "teclas" ? Visibility.Visible : Visibility.Collapsed;
        switch (id)
        {
            case "inicio": HomePage(); break;
            case "aparatos": GadgetsPage(); break;
            case "luces": LightPage(); break;
            case "teclas": KeysPage(); break;
            case "perfiles": ProfilesPage(); break;
            case "dial": DialPage(); break;
            case "baterias": BatteriesPage(); break;
            case "raton": MousePage(); break;
            case "sonido": SoundPage(); break;
            case "casa": RoomPage(); break;
            case "juegos": GamesPage(); break;
            case "extras": ExtrasPage(); break;
            default: SettingsPage(); break;
        }
    }

    private MessageBoxResult Ask(string text, string title, MessageBoxButton buttons = MessageBoxButton.OK, MessageBoxImage image = MessageBoxImage.None) => MessageBox.Show(this, L.T(text), title, buttons, image);

    /// <summary>Everything again in the language just chosen.</summary>
    private void Speak(string language)
    {
        _c.Config.Language = language; _c.SaveSoon(); L.Use(language);
        void Again(DependencyObject o) { if (o is Words w) w.Again(); foreach (var x in LogicalTreeHelper.GetChildren(o)) if (x is DependencyObject d) Again(d); }
        Again((DependencyObject)Content); foreach (var p in Pages) Theme.Name(_nav[p.Id], p.Name);
        _keys.Again(); _warned = ""; ShowStatus(); ShowBatteries(); Tray?.Invoke(); Go(_at == "" ? "bienvenida" : _at);
    }

    private bool _refreshing;
    /// <summary>From any thread: redraws the page, unless the person is in the middle of using it.</summary>
    private void Refresh()
    {
        if (_refreshing) return; _refreshing = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _refreshing = false; ShowStatus(); ShowBatteries();
            bool busy = IsKeyboardFocusWithin && System.Windows.Input.Keyboard.FocusedElement is TextBox or ComboBox or ComboBoxItem || System.Windows.Input.Mouse.LeftButton == System.Windows.Input.MouseButtonState.Pressed;
            if (!busy && _at is "inicio" or "aparatos" or "luces" or "baterias" or "raton" or "sonido" or "casa" or "perfiles" && !busy) Go(_at); else if (_at == "" && !busy) _live?.Invoke();
        });
    }

    private void ShowStatus()
    {
        foreach (string x in OnlyEverest) _nav[x].Visibility = _c.Config.HadEverest || x == "dial" && (_c.Galleon.Here || _c.Devices.ScreenBoard is not null) ? Visibility.Visible : Visibility.Collapsed;
        if (!_c.Config.HadEverest) { _status.Text = $"{_c.Devices.Gadgets.Count} aparatos\nPerfil: {_c.Active.Name}"; _dot.Fill = _c.Devices.Gadgets.Count > 0 ? Theme.Green : Theme.Faint; return; }
        (string s, Brush b) = _c.Rival is { } r ? ($"{r} está usando el teclado.", Theme.Red) : _c.Mute ? ("El Everest Max no contesta. Desenchúfalo unos segundos.", Theme.Red) : !_c.Connected ? ("No encuentro el Everest Max. Comprueba el cable.", Theme.Red)
            : _c.Stuck ? ("El teclado no acepta las luces.", Theme.Red) : ($"Everest Max conectado\nPerfil: {_c.Active.Name}", Theme.Green);
        _status.Text = s; _dot.Fill = b;

        string w = _c.Rival is not null ? "rival" : _c.Stuck && _c.Meddler ? "servicio" : _c.Stuck ? "atascado" : "";
        if (w == _warned) return;
        _warned = w; _warning.Children.Clear(); if (w == "") return;
        (string title, string text) = w switch
        {
            "rival" => ($"{_c.Rival} tiene el teclado ocupado", "Solo un programa puede manejarlo. Ciérralo y Veletapp toma el relevo en unos segundos."),
            "servicio" => ("Base Camp sigue funcionando por detrás", "Su servicio usa el teclado a la vez y por eso no obedece a las luces."),
            _ => ("El teclado se ha quedado atascado", "No acepta colores de ningún programa. Reinícialo; si sigue igual, desenchúfalo unos segundos."),
        };
        var fix = w == "atascado" ? Theme.Button("Reiniciar el teclado", _c.RestartKeyboard, true) : Theme.Button("Cerrarlo ahora", () => Controller.CloseRivals(), true);
        var t = Theme.Column(Theme.Text(title, 15, weight: FontWeights.SemiBold), Theme.Text(text + (w == "atascado" ? "" : " Windows te pedirá permiso."), 13, Theme.Dim)); t.Margin = new Thickness(14, 0, 14, 0); t.VerticalAlignment = VerticalAlignment.Center;
        var g = new DockPanel { Margin = new Thickness(0, 6, 0, 6) }; var badge = Theme.Icon("\uE7BA", 24, Theme.Red); DockPanel.SetDock(badge, Dock.Left); DockPanel.SetDock(fix, Dock.Right); g.Children.Add(badge); g.Children.Add(fix); g.Children.Add(t);
        g.Margin = new Thickness(18, 14, 14, 14); _warning.Children.Add(new Border { Background = Theme.B("#33242F"), CornerRadius = new CornerRadius(12), Child = g, Margin = new Thickness(0, 0, 0, 26) });
    }

    private void ShowBatteries()
    {
        _batteries.Children.Clear();
        foreach (var d in _c.Devices.States.Where(d => d.Online).Take(4)) _batteries.Children.Add(BatteryRow(d));
    }

    private static FrameworkElement BatteryRow(Devices.DeviceState d)
    {
        var g = new Grid { Margin = new Thickness(12, 4, 6, 4), ToolTip = L.T(d.Text), Opacity = d.Online ? 1 : 0.5 };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
        var icon = Theme.Icon(Glyph(d.Kind), 15, Theme.Dim); icon.Margin = new Thickness(0, 0, 11, 0);
        var bar = BatteryBar(d); Grid.SetColumn(bar, 1);
        var t = Theme.Text((d.Charging ? "⚡" : "") + d.Short, 12); t.TextAlignment = TextAlignment.Right; Grid.SetColumn(t, 2);
        g.Children.Add(icon); g.Children.Add(bar); g.Children.Add(t); return g;
    }

    private static string Glyph(Devices.DeviceKind k) => k switch
    { Devices.DeviceKind.Raton => "\uE962", Devices.DeviceKind.Auriculares => "\uE7F6", Devices.DeviceKind.Mando => "\uE7FC", Devices.DeviceKind.Teclado => "\uE765", Devices.DeviceKind.Altavoz => "\uE7F5", Devices.DeviceKind.Movil => "\uE8EA", _ => "\uE702" };

    private static Grid BatteryBar(Devices.DeviceState d, double height = 5)
    {
        var g = new Grid { Height = height, VerticalAlignment = VerticalAlignment.Center }; int p = Math.Clamp(d.Percent, 0, 100);
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(p, GridUnitType.Star) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100 - p, GridUnitType.Star) });
        var back = new Border { Background = Theme.Line, CornerRadius = new CornerRadius(height / 2) }; Grid.SetColumnSpan(back, 2);
        g.Children.Add(back); g.Children.Add(new Border { Background = d.Percent <= 20 && !d.Charging ? Theme.Red : Theme.Green, CornerRadius = new CornerRadius(height / 2) });
        return g;
    }
}

/// <summary>A width minus the margins.</summary>
internal sealed class Less : System.Windows.Data.IValueConverter
{
    private readonly double _by; public Less(double by) => _by = by;
    public object Convert(object v, Type t, object? p, System.Globalization.CultureInfo c) => v is double d ? Math.Max(0, d - _by) : 0.0;
    public object ConvertBack(object v, Type t, object? p, System.Globalization.CultureInfo c) => throw new NotSupportedException();
}
