using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Veletapp.Core;
using Veletapp.Devices;
using Veletapp.Keyboard;
using Veletapp.Sound;

namespace Veletapp.UI;

internal sealed partial class MainWindow
{
    // ---- dial y pantallas ------------------------------------------------------------------

    private static readonly (int, string)[] Delays = { (15, "15 segundos"), (30, "30 segundos"), (60, "1 minuto"), (120, "2 minutos"), (300, "5 minutos"), (600, "10 minutos"), (1800, "30 minutos"), (3600, "1 hora") };
    private static (int, string)[] With(int now) => Delays.Any(d => d.Item1 == now) ? Delays : Delays.Append((now, now + " segundos")).OrderBy(d => d.Item1).ToArray();

    private void DialPage()
    {
        var c = _c.Config; var d = c.Dial;
        void Set() => _c.DialChanged();
        if (_c.Galleon.Here) DeckCards(); if (_c.Devices.ScreenBoard is { } board) Add(VanguardCard(board)); if (!c.HadEverest) return;
        Add(Theme.Card(Theme.Column(
            Theme.Setting("Poner en hora", Theme.Switch(c.SyncClock, v => { c.SyncClock = v; _c.SyncClockNow(); _c.SaveSoon(); })),
            Theme.Setting("Esfera", Theme.Combo(new[] { (true, "Digital"), (false, "Analógica") }, c.DigitalClock, v => { c.DigitalClock = v; _c.SyncClockNow(); Set(); })),
            Theme.Setting("Formato", Theme.Combo(new[] { (false, "24 horas"), (true, "12 horas") }, c.Clock12, v => { c.Clock12 = v; _c.SyncClockNow(); _c.SaveSoon(); }))), "Reloj"));

        var menus = new StackPanel();
        foreach (var (m, name, note) in new[] { (DialMenus.Reloj, "Reloj", ""), (DialMenus.Perfil, "Perfil", "Los perfiles internos del teclado"), (DialMenus.Luces, "Luces", "Los efectos internos del teclado"), (DialMenus.Volumen, "Volumen", ""), (DialMenus.Brillo, "Brillo", ""),
            (DialMenus.Pc, "Estado del PC", "Procesador, gráfica, disco, red y memoria"), (DialMenus.Apm, "Pulsaciones por minuto", ""), (DialMenus.Propio, "Personalizado", "Girar el dial hace lo que elijas en Teclas") })
            menus.Children.Add(Theme.Setting(name, Theme.Switch((d.Menus & (int)m) != 0, v => { d.Menus = v ? d.Menus | (int)m : d.Menus & ~(int)m; Set(); }), note == "" ? null : note));
        Add(Theme.Card(menus, "Menús del dial"));

        Add(Theme.Card(Theme.Column(
            Theme.Setting("Color de los menús", Swatch(d.Color, v => { d.Color = v; Set(); })),
            Theme.Setting("Brillo de las pantallas", Theme.Slider(0, 100, d.Screens, 25, Pct, v => { d.Screens = (int)v; Set(); }, onRelease: true), "Del dial y de D1 a D4."),
            Theme.Setting("Protector de pantalla", Theme.Switch(d.Saver, v => { d.Saver = v; Set(); })),
            Theme.Setting("Muestra", Theme.Combo(DialFeed.Contents.Select(x => (x.Id, x.Name)).ToArray(), d.SaverShows, v => { d.SaverShows = v; Set(); })),
            Theme.Setting("Aparece tras", Theme.Combo(With(d.SaverSeconds), d.SaverSeconds, v => { d.SaverSeconds = v; Set(); })),
            Theme.Setting("Apagar la pantalla", Theme.Switch(d.Off, v => { d.Off = v; Set(); })),
            Theme.Setting("Se apaga tras", Theme.Combo(With(d.OffSeconds), d.OffSeconds, v => { d.OffSeconds = v; Set(); }))), "Pantalla"));

        Add(Theme.Card(Theme.Text("Gira y pulsa el dial para moverte por los menús. En «Personalizado», cada giro ejecuta la acción que le pongas.", 14, Theme.Dim)));
        Add(PictureCard(-1)); for (int i = 0; i < 4; i++) Add(PictureCard(i));
    }

    // ---- the Galleon's keys and the Vanguard's screen -----------------------------------------

    private int _deckKey = KeyMap.Deck1;
    private void DeckCards()
    {
        var c = _c.Config.Deck; void Set() { _c.SaveSoon(); _c.Galleon.Redraw(); }
        Add(Theme.Card(Theme.Column(
            Theme.Setting("Veletapp maneja estas teclas", Theme.Switch(c.On, v => { c.On = v; Set(); Go("dial"); }), _c.Galleon.Busy ? "Ahora las tiene el programa Stream Deck de Elgato. Ciérralo si quieres manejarlas desde aquí." : "Si no, quedan para el programa Stream Deck de Elgato."),
            Theme.Setting("Brillo", Theme.Slider(0, 100, c.Brightness, 5, Pct, v => { c.Brightness = (int)v; Set(); }, onRelease: true)),
            Theme.Setting("Pantalla grande", Theme.Combo(new[] { ("pc", "Hora y estado del PC"), ("reloj", "Solo la hora"), ("imagen", "Una imagen") }, c.Shows, v => { c.Shows = v; Set(); Go("dial"); })),
            c.Shows == "imagen" ? DeckPicture(GalleonDeck.Keys, 135, 72) : new StackPanel()), "Teclas con pantalla", "En pruebas: aún no se han probado en un Galleon real."));

        var pad = new UniformGrid { Columns = 3, Width = 288, HorizontalAlignment = HorizontalAlignment.Left };
        for (int i = 0; i < GalleonDeck.Keys; i++)
        {
            int id = KeyMap.Deck1 + i; var a = _c.ActionFor(id); var face = new Border { Height = 84, CornerRadius = new CornerRadius(14), Background = Theme.Raised, BorderThickness = new Thickness(2.5), BorderBrush = id == _deckKey ? Theme.Ink : Theme.Clear };
            if (Stored(c.Pictures[i]) is { } img) face.Background = new ImageBrush(img) { Stretch = Stretch.UniformToFill }; else face.Child = Theme.With(Theme.Text(a is null ? "" : GalleonDeck.Caption(a), 12), t => { t.TextAlignment = TextAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(6); });
            var b = Theme.Bare(face, KeyMap.NameOf(id), () => { _deckKey = id; Go("dial"); }); b.Margin = new Thickness(0, 0, 10, 10); pad.Children.Add(b);
        }
        var dials = Theme.Combo(Enumerable.Range(KeyMap.DeckDial, 6).Select(i => (i, KeyMap.NameOf(i))).Prepend((0, "Elige un giro")).ToArray(), _deckKey >= KeyMap.DeckDial ? _deckKey : 0, v => { if (v != 0) { _deckKey = v; Go("dial"); } }, 260);
        Add(Theme.Card(Theme.Column(pad, Theme.Setting("Los dos diales", dials, "Si no eliges nada, el izquierdo cambia el volumen y el derecho, el brillo de las luces.")), "Elige una tecla"));

        var p = _c.Active; int now = _deckKey; bool own = p.Keys.ContainsKey(now); var does = _c.ActionFor(now); var edit = new StackPanel();
        if (now < KeyMap.DeckDial) edit.Children.Add(DeckPicture(now - KeyMap.Deck1, 72, 72));
        edit.Children.Add(ActionEditor(does, own || does is not null && p == _c.Config.General, a => { _c.SetKey(p, now, a); Go("dial"); }, now < KeyMap.DeckDial));
        Add(Theme.Card(edit, KeyMap.NameOf(now), does is null ? "Todavía no hace nada propio." : own ? $"Función propia en el perfil «{p.Name}»." : "Usa la función del perfil General."));
    }

    private FrameworkElement DeckPicture(int i, double w, double h)
    {
        var shape = new Border { Width = w, Height = h, CornerRadius = new CornerRadius(14), Background = Theme.Raised, Margin = new Thickness(0, 0, 16, 0) }; string has = _c.Config.Deck.Pictures[i] ?? ""; if (Stored(has) is { } img) shape.Background = new ImageBrush(img) { Stretch = Stretch.UniformToFill };
        var state = Theme.Text(has == "" ? "Sin imagen propia se ve el icono o el nombre de lo que hace." : "", 13, Theme.Dim);
        var row = Theme.Row(shape, Theme.With(Theme.Button("Elegir imagen…", () =>
        {
            var f = new Microsoft.Win32.OpenFileDialog { Filter = L.T("Imágenes|*.png;*.jpg;*.jpeg;*.bmp;*.gif") }; if (f.ShowDialog(this) != true) return;
            try { _c.DeckPicture(i, f.FileName); Go("dial"); } catch (Exception ex) { state.Text = "No se ha podido guardar: " + ex.Message; }
        }), b => { b.VerticalAlignment = VerticalAlignment.Center; b.Margin = new Thickness(0, 0, 10, 0); }));
        if (has != "") row.Children.Add(Theme.With(Theme.Button("Quitar", () => { _c.DeckPicture(i, null); Go("dial"); }), b => b.VerticalAlignment = VerticalAlignment.Center));
        return Theme.With(Theme.Column(row, Theme.With(state, t => t.Margin = new Thickness(0, 7, 0, 0))), t => t.Margin = new Thickness(0, 4, 0, 10));
    }

    private Border VanguardCard(string name)
    {
        var state = Theme.Text("Sustituye a la primera imagen guardada en el teclado. Si no tiene ninguna, pon antes una con Corsair Web Hub.", 13, Theme.Dim); var shape = new Border { Width = 124, Height = 85, CornerRadius = new CornerRadius(12), Background = Theme.Raised, Margin = new Thickness(0, 0, 16, 0) };
        if (Stored(_c.Config.Deck.Vanguard) is { } img) shape.Background = new ImageBrush(img) { Stretch = Stretch.UniformToFill }; Button b = null!;
        b = Theme.Button("Elegir imagen…", async () =>
        {
            var f = new Microsoft.Win32.OpenFileDialog { Filter = L.T("Imágenes|*.png;*.jpg;*.jpeg;*.bmp;*.gif") }; if (f.ShowDialog(this) != true) return; b.IsEnabled = false;
            try { await _c.VanguardPicture(f.FileName, v => Dispatcher.BeginInvoke(() => state.Text = $"Guardando en el teclado… {v} %")); state.Text = "Guardada."; if (Stored(_c.Config.Deck.Vanguard) is { } i) shape.Background = new ImageBrush(i) { Stretch = Stretch.UniformToFill }; }
            catch (Exception ex) { state.Text = "No se ha podido guardar: " + ex.Message; Log.Write("[Vanguard] " + ex.Message); }
            b.IsEnabled = true;
        });
        b.HorizontalAlignment = HorizontalAlignment.Left; var t = Theme.Column(b, Theme.With(state, x => x.Margin = new Thickness(0, 7, 0, 0))); t.VerticalAlignment = VerticalAlignment.Center;
        var row = new DockPanel { Margin = new Thickness(0, 4, 0, 8) }; DockPanel.SetDock(shape, Dock.Left); row.Children.Add(shape); row.Children.Add(t);
        return Theme.Card(row, "Pantalla del " + name, "En pruebas: aún no se ha probado en un teclado real.");
    }

    internal static BitmapImage? Stored(string? name)
    {
        try { string f = Path.Combine(Paths.Data, name ?? "?"); if (!File.Exists(f)) return null; var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreImageCache; b.UriSource = new Uri(f); b.EndInit(); return b; }
        catch { return null; }
    }

    /// <summary>The picture of D1-D4 (0-3) or the dial (-1).</summary>
    private Border PictureCard(int key)
    {
        var state = Theme.Text(key < 0 ? "Tarda alrededor de un minuto. No desenchufes el teclado mientras tanto." : "Tarda unos 20 segundos. Las luces se paran mientras se guarda.", 13, Theme.Dim);
        var shape = new Border { Width = key < 0 ? 85 : 72, Height = 72, CornerRadius = new CornerRadius(key < 0 ? 36 : 14), Background = Theme.Raised, Margin = new Thickness(0, 0, 16, 0) };
        if (Stored(_c.Config.Dial.Pictures[key < 0 ? 4 : key]) is { } img) shape.Background = new ImageBrush(img) { Stretch = Stretch.UniformToFill };
        Button b = null!;
        b = Theme.Button("Elegir imagen…", async () =>
        {
            var f = new Microsoft.Win32.OpenFileDialog { Filter = L.T("Imágenes|*.png;*.jpg;*.jpeg;*.bmp;*.gif") }; if (f.ShowDialog(this) != true) return;
            b.IsEnabled = false;
            try { await _c.StorePicture(key, f.FileName, v => Dispatcher.BeginInvoke(() => state.Text = $"Guardando en el teclado… {v} %")); state.Text = "Guardada."; if (Stored(_c.Config.Dial.Pictures[key < 0 ? 4 : key]) is { } i) shape.Background = new ImageBrush(i) { Stretch = Stretch.UniformToFill }; }
            catch (Exception ex) { state.Text = "No se ha podido guardar: " + ex.Message; Log.Write("[Pantallas] " + ex); }
            b.IsEnabled = true;
        });
        var t = Theme.Column(b, Theme.With(state, x => x.Margin = new Thickness(0, 7, 0, 0))); t.VerticalAlignment = VerticalAlignment.Center;
        var row = new DockPanel { Margin = new Thickness(0, 4, 0, 8) }; DockPanel.SetDock(shape, Dock.Left); row.Children.Add(shape); row.Children.Add(t);
        return Theme.Card(row, key < 0 ? "Imagen del dial" : "Imagen de D" + (key + 1));
    }

    // ---- ratón -----------------------------------------------------------------------------

    private int _button;

    private void MousePage()
    {
        var d = _c.Devices; var m = _c.Config.Mouse; var p = _c.Active;
        Add(DeviceCard(DeviceKind.Raton, d.Mouse, d.State(DeviceKind.Raton), "Ratón", "Muévelo un poco para despertarlo. Reconoce los de Logitech y los de Corsair desde 2019.", s =>
        {
            s.Children.Add(Theme.Setting("Veletapp controla el ratón", Theme.Switch(m.Managed, v =>
            { if (v && !m.Managed) { m.Dpi = d.MouseDpi ?? m.Dpi; m.Rate = d.MouseRate ?? m.Rate; if (!m.Steps.Contains(m.Dpi)) m.Steps.Add(m.Dpi); } m.Managed = v; d.MouseSettingsChanged(); _c.SaveSoon(); Go("raton"); }), "Si no, usa los ajustes guardados en su memoria."));
            if (d.Mouse is { Lights: not LightKind.None } lit) s.Children.Add(Theme.Setting("Luces", LightChoice(lit, "raton"), LightHelp(lit)));
            if (d.MouseDpi is int now) s.Children.Add(Theme.Setting("Ahora mismo", Theme.Text($"{now} DPI" + (d.MouseRate is int hz ? $", {hz} Hz" : ""), 15, Theme.Dim)));
        }));
        if (m.Managed && d.Mouse is not null)
        {
            var levels = new StackPanel();
            if (p.Dpi > 0) levels.Children.Add(Theme.Text($"El perfil «{p.Name}» usa sus propios {p.Dpi} DPI.", 13, Theme.Dim));
            levels.Children.Add(Theme.Setting("Sensibilidad", Theme.Slider(100, Math.Min(12000, d.MaxDpi), m.Dpi, 50, v => $"{v:0} DPI", v => { m.Dpi = (int)v; d.MouseSettingsChanged(); _c.SaveSoon(); }, 260, true)));
            var steps = m.Steps.OrderBy(x => x).ToList(); m.Steps = steps;
            for (int i = 0; i < steps.Count; i++)
            {
                int n = i; levels.Children.Add(Theme.Setting("Nivel " + (i + 1), Theme.Row(Theme.Slider(100, 8000, steps[i], 50, v => $"{v:0} DPI", v => { m.Steps[n] = (int)v; _c.SaveSoon(); }, 220, true),
                    Theme.With(Theme.Button("Usar", () => { m.Dpi = m.Steps[n]; d.MouseSettingsChanged(); _c.SaveSoon(); Go("raton"); }), b => b.Margin = new Thickness(10, 0, 0, 0)))));
            }
            levels.Children.Add(Theme.Setting("Número de niveles", Theme.Combo(new[] { (1, "1"), (2, "2"), (3, "3"), (4, "4"), (5, "5") }, steps.Count, v => { while (m.Steps.Count > v) m.Steps.RemoveAt(m.Steps.Count - 1); while (m.Steps.Count < v) m.Steps.Add(Math.Min(8000, m.Steps[^1] * 2)); _c.SaveSoon(); Go("raton"); })));
            levels.Children.Add(Theme.Setting("Precisión", Theme.Slider(100, 1600, m.Precision, 50, v => $"{v:0} DPI", v => { m.Precision = (int)v; _c.SaveSoon(); }), "Mientras mantienes pulsado un botón con esa función."));
            Add(Theme.Card(levels, "Sensibilidad"));

            var sensor = new StackPanel();
            if (d.MouseRates.Length > 0) sensor.Children.Add(Theme.Setting("Frecuencia", Theme.Combo(d.MouseRates.Select(r => (r, r + " Hz")).ToArray(), m.Rate, v => { m.Rate = v; d.MouseSettingsChanged(); _c.SaveSoon(); }), "Más alta: más fluidez y más consumo de batería y procesador."));
            if (d.MouseRates.Length > 1)
            {
                sensor.Children.Add(Theme.Setting("Más rápido al jugar", Theme.Switch(m.Faster, v => { m.Faster = v; if (v && !d.MouseRates.Contains(m.GameRate)) m.GameRate = d.MouseRates.Max(); _c.ProfileDevicesChanged(); d.MouseSettingsChanged(); Go("raton"); }), "Nota cuándo hay un juego delante, sube la frecuencia y la baja unos segundos después de salir."));
                if (m.Faster) sensor.Children.Add(Theme.Setting("Frecuencia al jugar", Theme.Combo(d.MouseRates.Select(r => (r, r + " Hz")).ToArray(), m.GameRate, v => { m.GameRate = v; d.MouseSettingsChanged(); _c.SaveSoon(); }), "Si el perfil del juego tiene la suya, manda la del perfil."));
            }
            if (d.LiftOff is int lift) sensor.Children.Add(Theme.Setting("Altura de despegue", Theme.Combo(new[] { (0, "Baja"), (1, "Media"), (2, "Alta") }, m.LiftOff >= 0 ? m.LiftOff : lift, v => { m.LiftOff = v; d.MouseSettingsChanged(); _c.SaveSoon(); }), "A qué altura deja de moverse el puntero al levantar el ratón."));
            if (sensor.Children.Count > 0) Add(Theme.Card(sensor, "Sensor"));
        }

        if (d.CanStore)
        {
            var mem = Theme.Row(Theme.With(Theme.Button("Leer", d.ReadMemory), b => b.Margin = new Thickness(0, 0, 8, 0)));
            if (d.MemoryPage is not null) mem.Children.Add(Theme.Button("Guardar mis niveles", () => { if (Ask($"Se guardarán en el ratón {string.Join(", ", m.Steps.OrderBy(x => x))} DPI{(d.MemoryPage.Newer ? "" : $" y {Math.Min(m.Rate, 1000)} Hz")} en lugar de lo que tiene dentro. Hay una copia en la carpeta de datos.\n\n¿Guardarlo?", "Veletapp", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes) d.StoreInMouse(); }, true));
            Add(Theme.Card(Theme.Setting("Perfil dentro del ratón", mem, d.MemoryInfo ?? "Para llevarte tus niveles a otro PC sin instalar nada."), "Memoria"));
        }

        var list = new StackPanel(); var edit = new StackPanel();
        foreach (var (id, name) in MouseButtons.All)
            list.Children.Add(Theme.Setting(name, Theme.Button(_c.ButtonAction(id) is { } a ? Say(a) : "Normal", () => { _button = id; Edit(); })));
        Add(Theme.Card(list, "Botones", $"Perfil «{p.Name}». Funciona mientras Veletapp está abierta; el clic izquierdo y el derecho no se tocan."));
        Add(edit); if (_button != 0) Edit();

        void Edit()
        {
            edit.Children.Clear(); var now = _c.ButtonAction(_button);
            edit.Children.Add(Theme.Card(ActionEditor(now, now is not null, a => { _c.SetButton(a is null && !p.Buttons.ContainsKey(_button) ? _c.Config.General : p, _button, a); _button = 0; Go("raton"); }), MouseButtons.All.First(b => b.Id == _button).Name));
        }
        static string Say(KeyAction a) => a.Kind switch
        { ActionKind.Dpi => a.Value == "precision" ? "Precisión" : "Sensibilidad", ActionKind.Multimedia => ActionRunner.Media.FirstOrDefault(m => m.Id == a.Value).Name ?? "Multimedia", ActionKind.Atajo => a.Value, ActionKind.Bloquear => "Bloqueado", _ => Kinds.First(k => k.Item1 == a.Kind).Item2 };
    }

    // ---- auriculares -----------------------------------------------------------------------

    private static (string, string)[] SoundChoices(string? auto) => (auto is null ? Array.Empty<(string, string)>() : new[] { ("", auto) }).Concat(SoundPresets.All.Select(x => (x.Id, x.Name))).Append((SoundPresets.Own, "El mío")).ToArray();

    private static readonly Dictionary<string, string> SoundIcons = new()
    {
        ["neutro"] = "\uE9E9", ["fps"] = "\uE1D2", ["fpsacc"] = "\uE945", ["royale"] = "\uE707", ["sigilo"] = "\uE890", ["accion"] = "\uE7FC", ["arpg"] = "\uEA18", ["rpg"] = "\uE82D", ["rts"] = "\uE7C1", ["moba"] = "\uE902", ["mmo"] = "\uE716", ["terror"] = "\uE708",
        ["carreras"] = "\uE804", ["simulacion"] = "\uE709", ["deportes"] = "\uE805", ["lucha"] = "\uE9A9", ["superviv"] = "\uE913", ["plataformas"] = "\uE734", ["ritmo"] = "\uE8D6", ["cine"] = "\uE8B2", ["musica"] = "\uEC4F", ["voz"] = "\uE720", ["noche"] = "\uE793",
    };

    private bool _allOutputs;
    private void SoundPage()
    {
        var c = _c.Config; var q = c.Sound; var d = _c.Devices;
        Add(DeviceCard(DeviceKind.Auriculares, d.Headset, d.State(DeviceKind.Auriculares), "Auriculares", "Enciéndelos. Los de Logitech y Corsair muestran aquí su batería y sus ajustes; el ecualizador funciona con cualquiera.", s =>
        {
            if (d.Sidetone is int side) s.Children.Add(Theme.Setting("Oír tu propia voz", Theme.Slider(0, 100, side, 5, Pct, v => d.SetSidetone((int)v), onRelease: true)));
            if (d.HeadsetPreset is int own) s.Children.Add(Theme.Setting("Ecualizador de los auriculares", Theme.Combo(new[] { (1, "1"), (2, "2"), (3, "3") }, own, v => d.SetHeadsetPreset(v)), "Los tres que llevan dentro. Suena además del ecualizador de Veletapp: deja uno plano si usas los dos."));
            if (d.HeadsetSleep is int nap) s.Children.Add(Theme.Setting("Apagarse sin sonido", Theme.Combo(new[] { (0, "Nunca"), (5, "5 minutos"), (10, "10 minutos"), (15, "15 minutos"), (30, "30 minutos"), (60, "1 hora") }, nap, v => d.SetHeadsetSleep(v))));
            if (d.HeadsetLight is int lamp) s.Children.Add(Theme.Setting("Brillo de sus luces", Theme.Slider(0, 100, lamp, 10, Pct, v => d.SetHeadsetLight((int)v), onRelease: true), "A 0 % la batería dura más."));
            if (d.Headset is { Lights: not LightKind.None }) s.Children.Add(Theme.Setting("Luces", LightChoice(d.Headset!, "sonido"), LightHelp(d.Headset!)));
        }));

        if (Equalizer.Folder is null)
        {
            var need = Theme.Column(Theme.Text("Para ecualizar cualquier auricular, Veletapp usa Equalizer APO, gratuito y de código abierto. Se instala una vez, no tienes que abrirlo nunca y no añade retardo.\n\n1. Descárgalo e instálalo.\n2. Cuando pregunte por los dispositivos, marca todos tus auriculares.\n3. Reinicia el PC. Veletapp hará el resto.", 14, Theme.Dim),
                Theme.With(Theme.Button("Abrir la página oficial", () => Process.Start(new ProcessStartInfo("https://sourceforge.net/projects/equalizerapo/") { UseShellExecute = true }), true), b => b.Margin = new Thickness(0, 14, 0, 6)));
            Add(Theme.Card(need, "Falta una pieza para el ecualizador"));
        }

        var e = _c.Sound; var curve = new CurveView { Height = 150, Margin = new Thickness(0, 6, 0, 10) }; void Draw() => curve.Show(e.Bands(e.Current), e.Correction, q.Strength / 100.0);
        void Changed() { _c.SaveSoon(); e.Update(null, _c.Active.Sound); Draw(); }
        string name = e.Current == SoundPresets.Own ? "El mío" : SoundPresets.Find(e.Current)?.Name ?? "";
        Draw();
        var top = Theme.Column(Theme.Setting("Ecualizador", Theme.Switch(q.On, v => { q.On = v; Changed(); })),
            Theme.Setting("Elegir según el juego", Theme.Switch(q.Fixed == "", v => { q.Fixed = v ? "" : e.Current; Changed(); Go("sonido"); }), "Cambia solo al pasar de un programa a otro."),
            Theme.Setting("Para lo demás", Theme.Combo(SoundChoices(null), q.Usual, v => { q.Usual = v; Changed(); }, 260)),
            Theme.Setting("Corregir cada auricular", Theme.Switch(q.Correct, v => { q.Correct = v; Changed(); Go("sonido"); }), "Compensa los picos y huecos medidos de tu modelo. Abajo ves cuál se usa."),
            Theme.Setting("Espacio", Theme.Combo(Equalizer.Spaces, q.Space, v => { q.Space = v; Changed(); }), "Altavoces: como si sonara delante de ti. Amplio: más separación."),
            Theme.Setting("Envolvente de Windows", Theme.Button("Abrir ajustes", () => Process.Start(new ProcessStartInfo("ms-settings:sound") { UseShellExecute = true })), "7.1 virtual con Windows Sonic: Propiedades del dispositivo → Audio espacial. No lo combines con «Altavoces»."),
            Theme.Setting("Intensidad", Theme.Slider(0, 150, q.Strength, 10, Pct, v => { q.Strength = (int)v; Changed(); }, onRelease: true)));
        Add(Theme.Card(Theme.Column(curve, top), name, e.Why + (e.Problem is { } bad && bad != "falta" ? ". No se puede guardar: " + bad : "")));

        var tiles = new WrapPanel { Margin = new Thickness(0, 0, -10, 36) };
        foreach (var x in SoundPresets.All.Append(new SoundPreset(SoundPresets.Own, "El mío", "Mueve las bandas a tu gusto", q.Bands)))
        {
            bool on = x.Id == e.Current; var t = Theme.Column(Theme.Text(x.Name, 13.5, on ? Theme.Night : Theme.Ink, FontWeights.SemiBold, false), Theme.With(Theme.Text(x.Note, 11.5, on ? Theme.B("#4A5878") : Theme.Dim), n => n.MaxHeight = 32)); t.Width = 168;
            var b = new Button { Width = 244, Height = 66, Padding = new Thickness(14, 6, 10, 6), Margin = new Thickness(0, 0, 10, 10), HorizontalContentAlignment = HorizontalAlignment.Left, Background = on ? Theme.Ink : Theme.Panel, BorderThickness = new Thickness(0),
                Content = Theme.Row(Theme.With(Theme.Icon(SoundIcons.GetValueOrDefault(x.Id, "\uE9E9"), 20, on ? Theme.Night : Theme.Dim), i => { i.Width = 26; i.Margin = new Thickness(0, 0, 12, 0); }), t) };
            Theme.Name(b, x.Name); b.Click += (_, _) => { q.Fixed = x.Id; Changed(); Go("sonido"); }; tiles.Children.Add(b);
        }
        Add(tiles);
        if (q.Correct) Add(ModelsCard());
        var outs = new StackPanel();
        var known = e.Outputs.OrderByDescending(o => o.On && o.Device.Here).ThenByDescending(o => o.On).ThenByDescending(o => o.Device.Here).ToList(); var shown = _allOutputs ? known : known.Where(o => o.On).ToList();
        foreach (var o in shown)
            outs.Children.Add(Theme.Setting(o.Device.Name, Theme.Switch(o.On, v => { e.Choose(o.Device, v); _c.SaveSoon(); Go("sonido"); }), (o.Device.Here ? "Conectado" : "Sin conectar") + (o.On && !o.Ready ? ". Falta marcarlo en Equalizer APO" : "")));
        if (known.Count > shown.Count || _allOutputs) outs.Children.Add(Theme.Setting(_allOutputs ? "Todas las salidas del PC" : $"Otras {known.Count - shown.Count} salidas del PC", Theme.Button(_allOutputs ? "Ocultar" : "Mostrar", () => { _allOutputs = !_allOutputs; Go("sonido"); }), "Altavoces, pantallas y salidas que no parecen auriculares."));
        if (Equalizer.Folder is not null) outs.Children.Add(Theme.Setting("Activarlo en unos auriculares nuevos", Theme.Button("Elegir dispositivos", Equalizer.OpenSelector), "Solo una vez por cada uno: márcalo en la ventana que se abre y reinicia si lo pide."));
        Add(Theme.Card(outs, "Dónde se aplica", "Cualquier auricular entra solo, por cable, USB o Bluetooth. Si Veletapp confunde alguno, cámbialo aquí."));


        var mic = new StackPanel();
        if (Audio.MicMuted() is bool muted) mic.Children.Add(Theme.Setting("Silenciado", Theme.Switch(muted, Audio.SetMicMuted)));
        if (Audio.MicLevel() is int level) mic.Children.Add(Theme.Setting("Nivel", Theme.Slider(0, 100, level, 5, Pct, v => Audio.SetMicLevel((int)v), onRelease: true)));
        mic.Children.Add(Theme.Setting("Sonido de tu voz", Theme.Combo(Equalizer.Mics.Select(x => (x.Id, x.Name)).ToArray(), q.Mic, v => { q.Mic = v; Changed(); }, 260), "Necesita Equalizer APO, con el micrófono de los auriculares marcado en su instalador."));
        mic.Children.Add(Theme.Setting("Refuerzo", Theme.Slider(-6, 12, q.MicGain, 1, v => $"{v:+0;-0;0} dB", v => { q.MicGain = (int)v; Changed(); }, onRelease: true)));
        Add(Theme.Card(mic, "Micrófono"));

        if (e.Current == SoundPresets.Own)
        {
            var bands = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            for (int i = 0; i < 10; i++)
            {
                int n = i; var v = Theme.Text(q.Bands[n].ToString("+0.#;-0.#;0"), 12, Theme.Dim); v.TextAlignment = TextAlignment.Center;
                var s = new Slider { Orientation = Orientation.Vertical, Height = 170, Width = 60, Minimum = -12, Maximum = 12, Value = q.Bands[n], TickFrequency = 0.5, IsSnapToTickEnabled = true, SmallChange = 0.5, LargeChange = 2 };
                Theme.Name(s, SoundPresets.Hz[n] + " hercios"); s.ValueChanged += (_, a) => { q.Bands[n] = a.NewValue; v.Text = a.NewValue.ToString("+0.#;-0.#;0"); Changed(); };
                bands.Children.Add(Theme.Column(v, s, Theme.With(Theme.Text(SoundPresets.Hz[n] >= 1000 ? SoundPresets.Hz[n] / 1000 + "k" : SoundPresets.Hz[n].ToString(), 12), t => t.TextAlignment = TextAlignment.Center)));
            }
            var start = Theme.Setting("Partir de", Theme.Combo(SoundPresets.All.Select(x => (x.Id, x.Name)).ToArray(), "", v => { SoundPresets.Find(v)!.Bands.CopyTo(q.Bands, 0); Changed(); Go("sonido"); }, 260));
            Add(Theme.Card(Theme.Column(start, bands), "Mis bandas"));
        }
    }

    private string? _asking; private string _query = "";

    /// <summary>Which measured model each pair of headphones is, and how to change it.</summary>
    private Border ModelsCard()
    {
        var e = _c.Sound; var s = new StackPanel();
        foreach (string name in e.Outputs.Where(o => o.On).OrderByDescending(o => o.Device.Here).Select(o => o.Device.Name).Distinct())
        {
            var m = e.Models.Of(name); bool works = e.Models.For(name) is not null;
            string note = e.Models.Refused(name) ? "Sin corrección" : m is not null ? $"{m.Name}, medido por {m.By}" + (works ? "" : ". Descargando…") : works ? "Corsair Virtuoso RGB Wireless SE, medido por Rtings" : e.Models.Count == 0 ? "Sin lista de modelos todavía" : Measured.Hint(name) != "" ? "Elige cuál de ellos es: su nombre no lo dice" : "Nadie ha publicado su medición, o Windows no dice el modelo";
            s.Children.Add(Theme.Setting(name, Theme.Button(_asking == name ? "Cerrar" : m is null && !works ? "Elegir modelo" : "Cambiar", () => { _asking = _asking == name ? null : name; _query = Measured.Hint(name); Go("sonido"); }), note));
            if (_asking != name) continue;
            var found = new StackPanel { Margin = new Thickness(0, 4, 0, 14) }; var box = Theme.Box(_query, v => { _query = v; Show(); }, 320); s.Children.Add(Theme.Setting("Busca tu modelo", box, "Por ejemplo: Cloud II, WH-1000XM5, AirPods Pro 2.")); s.Children.Add(found); Show();
            void Show()
            {
                found.Children.Clear();
                foreach (var x in e.Models.Find(_query)) found.Children.Add(Theme.With(Theme.Button($"{x.Name}, por {x.By}", () => { _asking = null; e.ChooseModel(name, x); _c.SaveSoon(); Go("sonido"); }), b => b.Margin = new Thickness(0, 0, 0, 6)));
                if (_query.Trim().Length > 1 && found.Children.Count == 0) found.Children.Add(Theme.Text("Ninguno con ese nombre.", 13, Theme.Dim));
                if (!e.Models.Refused(name)) found.Children.Add(Theme.Button("Sin corrección", () => { _asking = null; e.ChooseModel(name, null); _c.SaveSoon(); Go("sonido"); }));
            }
        }
        if (s.Children.Count == 0) s.Children.Add(Theme.Text("Conecta unos auriculares.", 13, Theme.Dim));
        return Theme.Card(s, "Corrección por modelo", "Miles de auriculares medidos por el proyecto AutoEq, de código abierto.");
    }

    // ---- baterías --------------------------------------------------------------------------

    private void BatteriesPage()
    {
        var c = _c.Config; var all = _c.Devices.States; var list = new StackPanel();
        foreach (var d in all)
        {
            var bar = BatteryBar(d, 8); bar.Width = 150; bar.Margin = new Thickness(0, 0, 14, 0); var n = Theme.Text((d.Charging ? "⚡ " : "") + d.Short, 15, d.Online ? Theme.Ink : Theme.Dim, wrap: false); n.Width = 62; n.TextAlignment = TextAlignment.Right; n.Margin = new Thickness(0, 0, 16, 0);
            var show = Theme.Switch(!c.BatteryHidden.Contains(d.Id), v => { c.BatteryHidden = c.BatteryHidden.Where(x => x != d.Id).Concat(v ? Array.Empty<string>() : new[] { d.Id }).ToList(); _c.SaveSoon(); Tray?.Invoke(); }); show.ToolTip = "Mostrar junto al reloj"; show.IsEnabled = c.BatteryIcons;
            var row = Theme.Setting(d.Name, Theme.Row(bar, n, show), d.Online ? (d.Charging ? "Cargando" : d.Rough ? "Solo indica el nivel aproximado" : null) : "Apagado o en reposo");
            Theme.Name(show, d.Name + " junto al reloj"); list.Children.Add(Pictured(row, d));
        }
        if (all.Count == 0) list.Children.Add(Theme.Text("Ahora mismo no contesta ninguno. El ratón y los auriculares se duermen solos: aparecen en cuanto los usas.", 14, Theme.Dim));
        Add(Theme.Card(list, "Conectados", "El interruptor de cada uno decide si tiene icono junto al reloj."));
        var away = _c.Devices.Away;
        if (away.Count > 0)
        {
            var off = new StackPanel();
            foreach (var d in away)
            {
                var bar = BatteryBar(d, 8); bar.Width = 150; bar.Margin = new Thickness(0, 0, 14, 0); var n = Theme.Text(d.Short, 15, Theme.Dim, wrap: false); n.Width = 72; n.TextAlignment = TextAlignment.Right;
                var row = Theme.Row(bar, n); if (d.Id.StartsWith("visto-")) { var x = Theme.Button("Olvidar", () => { _c.Devices.Forget(d.Name); }); x.Margin = new Thickness(14, 0, 0, 0); row.Children.Add(x); }
                off.Children.Add(Pictured(Theme.Setting(d.Name, row, d.Online ? "Conectado, pero no informa de su batería" : d.Percent < 0 ? "Aparecerá al conectarlo, si informa de su batería" : null), d));
            }
            Add(Theme.Card(off, "Sin conectar", "Los vinculados y los que ya has usado alguna vez, con su última batería. Suben arriba al encenderlos."));
        }
        Add(Theme.Card(Theme.Column(
            Theme.Setting("Un icono por batería junto al reloj", Theme.Switch(c.BatteryIcons, v => { c.BatteryIcons = v; _c.SaveSoon(); Tray?.Invoke(); Go("baterias"); }), "Windows puede esconderlos tras la flecha ^; arrástralos al lado del reloj para verlos siempre."),
            Theme.Setting("Mostrar el número en el icono", Theme.Switch(c.BatteryNumbers, v => { c.BatteryNumbers = v; _c.SaveSoon(); Tray?.Invoke(); }), "Si no, el dibujo del aparato se va vaciando."),
            Theme.Setting("Avisar de batería baja", Theme.Slider(5, 50, c.LowBattery, 5, Pct, v => { c.LowBattery = (int)v; _c.SaveSoon(); }))), "Junto al reloj"));
        Add(Theme.Card(Theme.Column(
            Theme.Setting("Mandos de PlayStation por Bluetooth", Theme.Switch(c.WakePads, v => { c.WakePads = v; _c.SaveSoon(); _c.Devices.Others.Look(); }), (_c.Devices.Others.SilentPad ? "Tienes uno conectado que no dice su batería: actívalo para verla. " : "") + "Les pide sus datos completos. Algún juego antiguo puede no reconocer el mando hasta que lo vuelvas a conectar."),
            Theme.Setting("Volver a mirar", Theme.Button("Actualizar", () => _c.Devices.Others.Look()), "Los dispositivos nuevos entran solos en unos segundos.")), "Mandos y Bluetooth", "Aparecen los que dan su batería a Windows. Algunos aparatos Bluetooth no lo hacen, y los que usan receptor propio necesitan soporte específico."));
    }

    /// <summary>A row with the device's drawing before its name.</summary>
    private Grid Pictured(Grid row, DeviceState d)
    {
        ((FrameworkElement)row.Children[0]).Margin = new Thickness(76, 0, 20, 0); row.MinHeight = 48;
        row.Children.Add(new Border { Width = 58, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Child = new Portrait(d.Kind, d.Kind == DeviceKind.Teclado ? 24 : 46, true, LookOf(d.Kind, d.Name)) { HorizontalAlignment = HorizontalAlignment.Center } });
        return row;
    }
}

/// <summary>How the chosen sound changes each frequency.</summary>
internal sealed class CurveView : FrameworkElement
{
    private double[] _bands = new double[10]; private List<SoundPresets.Filter>? _correct; private double _strength = 1;
    public void Show(double[] bands, List<SoundPresets.Filter>? correct, double strength) { _bands = (double[])bands.Clone(); _correct = correct; _strength = strength; InvalidateVisual(); }

    protected override void OnRender(DrawingContext d)
    {
        double w = ActualWidth, h = ActualHeight - 18; if (w < 10 || h < 10) return;
        double X(double hz) => w * Math.Log(hz / 20) / Math.Log(1000); double Y(double db) => h / 2 - Math.Clamp(db, -13, 13) / 13 * h / 2;
        var line = new Pen(Theme.Line, 1); foreach (double db in new[] { -12.0, -6, 0, 6, 12 }) d.DrawLine(line, new Point(0, Y(db)), new Point(w, Y(db)));
        foreach (var (hz, t) in new[] { (32, "32"), (125, "125"), (500, "500"), (2000, "2k"), (8000, "8k") })
            d.DrawText(new FormattedText(t, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 11, Theme.Dim, VisualTreeHelper.GetDpi(this).PixelsPerDip), new Point(X(hz) - 8, h + 3));
        Draw(SoundPresets.Filters(_bands, null, _strength), Theme.Green, true);
        if (_correct is not null) Draw(SoundPresets.Filters(_bands, _correct, _strength), Theme.Dim, false);

        void Draw(List<SoundPresets.Filter> f, Brush b, bool fill)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                if (fill) c.BeginFigure(new Point(0, Y(0)), true, false);
                for (int i = 0; i <= 160; i++)
                {
                    double hz = 20 * Math.Pow(1000, i / 160.0), s = 0; foreach (var x in f) s += SoundPresets.Response(x, hz); var p = new Point(X(hz), Y(s));
                    if (i == 0 && !fill) c.BeginFigure(p, false, false); else c.LineTo(p, i > 0, true);
                }
                if (fill) c.LineTo(new Point(w, Y(0)), false, false);
            }
            var soft = b.Clone(); soft.Opacity = 0.18; d.DrawGeometry(fill ? soft : null, new Pen(b, fill ? 2.5 : 1.5) { LineJoin = PenLineJoin.Round, DashStyle = fill ? DashStyles.Solid : DashStyles.Dash }, g);
        }
    }
}
