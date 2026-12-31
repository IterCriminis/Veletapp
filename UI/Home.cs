using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Veletapp.Core;
using Veletapp.Devices;
using Veletapp.Keyboard;
using Veletapp.Sound;

namespace Veletapp.UI;

internal sealed partial class MainWindow
{
    // ---- the look of each effect ---------------------------------------------------------------

    private static readonly Dictionary<EffectKind, Brush> Art = new()
    {
        [EffectKind.Ambilight] = Across("#FF7A3C", "#C95BD0", "#5B7CF5", "#38B6EA"), [EffectKind.Musica] = Across("#4CCF90", "#D2C75A", "#FF7A3C", "#D2C75A", "#4CCF90"), [EffectKind.Ondas] = Ring("#8FE3FF", "#2F6FE0", "#1B2C66"),
        [EffectKind.Reactiva] = Ring("#FFFFFF", "#5A6C99", "#232E4A"), [EffectKind.Fuego] = Theme.Down("#4A1424", 0, "#E5443B", 0.5, "#FFB02E", 1), [EffectKind.Lluvia] = Theme.Down("#142250", 0, "#3F9BF5", 1), [EffectKind.Ola] = Across("#1B3A8F", "#3CC7C0", "#1B3A8F"),
        [EffectKind.Tornado] = Slant("#F2567A", "#8D62F0", "#38B6EA", "#4CCF90"), [EffectKind.Respiracion] = Ring("#C9A6FF", "#6A4BC4", "#2A2456"), [EffectKind.Fijo] = Across("#FF7A2F", "#FF7A2F"), [EffectKind.Pintado] = Blocks("#F2567A", "#D2C75A", "#4CCF90", "#5B7CF5"),
        [EffectKind.EstadoPc] = Across("#4CC38A", "#D2C75A", "#FF6B57"), [EffectKind.Apagado] = Across("#1C253B", "#1C253B"),
    };
    private static Brush Across(params string[] c) => Lines(c, new Point(0, 0), new Point(1, 0)); private static Brush Slant(params string[] c) => Lines(c, new Point(0, 0), new Point(1, 1));
    private static Brush Lines(string[] c, Point a, Point z) { var b = new LinearGradientBrush { StartPoint = a, EndPoint = z }; for (int i = 0; i < c.Length; i++) b.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(c[i]), i / Math.Max(1.0, c.Length - 1))); b.Freeze(); return b; }
    private static Brush Blocks(params string[] c) { var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) }; for (int i = 0; i < c.Length; i++) { var x = (Color)ColorConverter.ConvertFromString(c[i]); b.GradientStops.Add(new GradientStop(x, i / (double)c.Length)); b.GradientStops.Add(new GradientStop(x, (i + 1) / (double)c.Length)); } b.Freeze(); return b; }
    private static Brush Ring(string inside, string middle, string outside) { var b = new RadialGradientBrush { RadiusX = 0.75, RadiusY = 1.1, Center = new Point(0.5, 0.35), GradientOrigin = new Point(0.5, 0.35) }; b.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(inside), 0)); b.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(middle), 0.35)); b.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(outside), 1)); b.Freeze(); return b; }

    private static readonly Brush Foot = Theme.Down("#00000000", 0.2, "#B0101626", 1), Chosen = Theme.Ink;

    private Button EffectTile(EffectKind kind, string name, string? note, bool on, Action click, double height)
    {
        var g = new Grid { Height = height }; g.Children.Add(new Border { CornerRadius = new CornerRadius(12), Background = Art[kind] }); g.Children.Add(new Border { CornerRadius = new CornerRadius(12), Background = Foot });
        var t = Theme.Column(Theme.Text(name, 14, weight: FontWeights.SemiBold, wrap: false)); if (note is not null) t.Children.Add(Theme.Text(note, 12, Theme.B("#D3DBEA"), wrap: false)); t.VerticalAlignment = VerticalAlignment.Bottom; t.Margin = new Thickness(13, 0, 10, 10); g.Children.Add(t);
        if (on) g.Children.Add(new Border { CornerRadius = new CornerRadius(12), BorderBrush = Chosen, BorderThickness = new Thickness(2.5) });
        return Theme.Bare(g, name + (on ? ", elegido" : ""), click);
    }

    private static UniformGrid Even(int columns, IEnumerable<UIElement> items) { var g = new UniformGrid { Columns = columns, Margin = new Thickness(-6, 0, -6, 0) }; foreach (var i in items) { ((FrameworkElement)i).Margin = new Thickness(6); g.Children.Add(i); } return g; }

    // ---- inicio --------------------------------------------------------------------------------

    private void HomePage()
    {
        var c = _c; var light = c.Active.Light; string effect = Controller.Effects.First(e => e.Kind == light.Effect).Name;
        _title.Text = c.Active.Name; _subtitle.Text = light.Effect == EffectKind.Apagado ? "Las luces están apagadas" : $"{L.T(effect)}: {Lower(L.T(EffectLook[light.Effect].Note))}";

        // The desk: only what is connected and switched on, at the foot of the mountain.
        var desk = new Grid { Margin = new Thickness(0, 116, 0, 0) }; _alive.Add(_scene);
        var gadgets = c.Devices.Gadgets; bool everest = c.Config.HadEverest && c.Connected; var other = everest ? null : gadgets.FirstOrDefault(g => g.Kind == DeviceKind.Teclado); bool board = everest || other is not null;
        var on = Desk.Awake(gadgets.Where(g => g.Id != other?.Id), c.Devices.States, c.Devices.Away, c.Devices.Mouse is not null ? c.Devices.MouseDpi : null);
        string plugged = Plugged(); on.AddRange(Desk.Plugged(plugged.Split('\n', StringSplitOptions.RemoveEmptyEntries), gadgets.Select(g => g.Name).Concat(c.Devices.States.Select(s => s.Name)).Concat(c.Devices.Away.Select(s => s.Name))));
        if (board)
        {
            var keys = new KeyboardView(c); desk.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = Math.Min(640, 640 * keys.Share) });
            var halo = new Halo(c) { Margin = new Thickness(-46, -38, -46, -38) }; _alive.Add(keys); _alive.Add(halo); var picture = new Grid(); picture.Children.Add(halo); picture.Children.Add(keys);
            Put(desk, 0, picture, everest ? "Everest Max" : Neat(other!.Name), "Conectado" + (everest && (c.HasDial || c.HasPad) ? ", con " + (c.HasDial && c.HasPad ? "dial y numérico" : c.HasDial ? "dial" : "numérico") : ""), "luces");
        }
        int beside = board ? 2 : 5; Line(desk, on.Take(beside));
        if (!board && on.Count == 0) desk.Children.Add(Theme.With(Theme.Column(Theme.Text("Ningún aparato encendido", 17, weight: FontWeights.SemiBold), Theme.Text("Enciende o conecta uno y aparecerá aquí.", 13, Theme.Dim)), t => t.Margin = new Thickness(0, 60, 0, 0)));
        Add(desk);
        foreach (var row in on.Skip(beside).Chunk(5)) { var g = new Grid { Margin = new Thickness(0, 30, 0, 0) }; Line(g, row); Add(g); }

        var now = new Grid { Margin = new Thickness(0, 34, 0, 26) }; for (int i = 0; i < 4; i++) now.ColumnDefinitions.Add(new ColumnDefinition());
        var level = Theme.Text($"{c.Config.Brightness} %", 21, weight: FontWeights.SemiBold, wrap: false); var slide = Theme.Slider(0, 100, c.Config.Brightness, 5, _ => "", v => { c.SetBrightness((int)v); level.Text = $"{v:0} %"; }, 150); Theme.Name(slide.Children[0], "Brillo"); slide.Children.RemoveAt(1); slide.Margin = new Thickness(-2, 0, 0, 0);
        var heat = Theme.Text("", 21, weight: FontWeights.SemiBold, wrap: false); var load = Theme.Text("", 13, Theme.Dim, wrap: false);
        string sound = c.Config.Sound.On ? c.Sound.Current == SoundPresets.Own ? "El mío" : SoundPresets.Find(c.Sound.Current)?.Name ?? "" : "Sin ecualizar";
        Fact(0, "Brillo", level, slide); Fact(1, "Sonido", Theme.Text(sound, 21, weight: FontWeights.SemiBold, wrap: false), Theme.Text(c.Config.Sound.On ? c.Sound.Why : "", 13, Theme.Dim, wrap: false)); Fact(2, "Gráfica", heat, load);
        int low = c.Devices.States.Count(s => s.Online && !s.Charging && s.Percent <= c.Config.LowBattery), many = c.Devices.States.Count(s => s.Online);
        Fact(3, "Baterías", Theme.Text(low > 0 ? low == 1 ? "1 baja" : low + " bajas" : many == 0 ? "En reposo" : "Todas bien", 21, low > 0 ? Theme.Red : Theme.Ink, FontWeights.SemiBold, false), Theme.Bare(Theme.Text("Ver todas", 13, Theme.Dim, wrap: false), "Ver todas las baterías", () => Go("baterias")));
        Add(now);

        if (c.Updates.New is not null) Add(Theme.Card(VersionSetting()));
        var quick = new[] { EffectKind.Ambilight, EffectKind.Fuego, EffectKind.Ola, EffectKind.Musica }.ToList(); if (!quick.Contains(light.Effect)) quick[3] = light.Effect;
        var tiles = quick.Select(k => (UIElement)EffectTile(k, Controller.Effects.First(e => e.Kind == k).Name, null, k == light.Effect, () => { light.Effect = k; c.ShowEffect(); c.SaveSoon(); Go("inicio"); }, 84)).ToList();
        var more = new Border { CornerRadius = new CornerRadius(12), Background = Theme.Panel, Height = 84, Child = Theme.With(Theme.Text("Todos los efectos", 14, weight: FontWeights.SemiBold), t => { t.VerticalAlignment = VerticalAlignment.Bottom; t.Margin = new Thickness(13, 0, 10, 10); }) };
        tiles.Add(Theme.Bare(more, "Todos los efectos", () => Go("luces"))); Add(Even(5, tiles));

        _live = () => { var pc = c.Pc.Read(); heat.Text = pc.GpuTemp is double t ? $"{t:0} °C" : "Sin dato"; load.Text = $"{pc.Gpu:0} % de uso"; if (Plugged() != plugged) Refresh(); }; _live();

        string Plugged() => string.Join("\n", c.Sound.Outputs.Where(o => o.On && o.Device.Here).Select(o => o.Device.Name));
        void Put(Grid row, int column, UIElement picture, string name, string note, string page)
        {
            var words = Theme.Column(Theme.Text(name, name.Length > 15 && column > 0 ? 15 : 17, weight: FontWeights.SemiBold, wrap: false), Theme.Text(note, 13, Theme.Dim, wrap: false)); words.Margin = new Thickness(0, 18, 0, 0);
            var g = new Grid(); g.RowDefinitions.Add(new RowDefinition()); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); Grid.SetRow(words, 1); ((FrameworkElement)picture).VerticalAlignment = VerticalAlignment.Bottom; g.Children.Add(picture); g.Children.Add(words);
            var b = Theme.Bare(g, $"{name}, {note}", () => Go(page)); b.VerticalAlignment = VerticalAlignment.Bottom; b.Margin = new Thickness(column == 0 ? 0 : 44, 0, 0, 0); Grid.SetColumn(b, column); row.Children.Add(b);
        }
        void Line(Grid row, IEnumerable<Desk.Shown> devices)
        {
            foreach (var d in devices)
            {
                int column = row.ColumnDefinitions.Count; row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((d.Kind == DeviceKind.Raton ? 170 : 190) - (column == 0 ? 20 : 0)) });
                var face = new Portrait(d.Kind, d.Kind == DeviceKind.Raton ? 138 : d.Kind == DeviceKind.Teclado ? 60 : 150, true, LookOf(d.Kind, d.Name)) { HorizontalAlignment = HorizontalAlignment.Left, Lit = () => c.Devices.Lit(d.Name) }; _alive.Add(face); Put(row, column, face, Neat(d.Name), d.Note, d.Page);
            }
        }
        void Fact(int column, string label, UIElement value, UIElement below)
        {
            var s = Theme.Column(Theme.Text(label, 13, Theme.Dim, wrap: false), value, below); ((FrameworkElement)value).Margin = new Thickness(0, 3, 0, 4); ((FrameworkElement)below).HorizontalAlignment = HorizontalAlignment.Left;
            var b = new Border { Child = s, BorderBrush = Theme.Line, BorderThickness = new Thickness(column == 0 ? 0 : 1, 0, 0, 0), Padding = new Thickness(column == 0 ? 0 : 22, 0, 12, 0) }; Grid.SetColumn(b, column); now.Children.Add(b);
        }
    }

    private static string Lower(string s) => s.Length > 1 && char.IsUpper(s[1]) ? s : char.ToLower(s[0]) + s[1..];

    /// <summary>Short enough to go under a picture.</summary>
    internal static string Neat(string s)
    {
        // "Auriculares (Realtek(R) Audio)": what is inside says more, but not when it is just the sound card.
        if (s.EndsWith(')') && s.IndexOf(" (") is > 0 and int i) s = Desk.Look(DeviceKind.Auriculares, s) == "cable" ? "Auriculares" : s[(i + 2)..^1];
        foreach (string w in new[] { "CORSAIR ", "Corsair ", "Logitech ", "LOGITECH ", " Wireless Gaming Mouse", " Gaming Headset", " Wireless" }) s = s.Replace(w, ""); s = s.Trim();
        return s == "VIRTUOSO" ? "Virtuoso" : s.StartsWith("Stadia") ? "Stadia" : s.Length == 0 ? "Aparato" : s;
    }

    /// <summary>The drawing chosen for a device, or the one its name suggests.</summary>
    private string LookOf(DeviceKind kind, string name) => _c.Config.Looks.TryGetValue(name, out var own) ? own : Desk.Look(kind, name);

    // ---- todos los aparatos ----------------------------------------------------------------------

    private void GadgetsPage()
    {
        var hub = _c.Devices; var list = new StackPanel();
        if (_c.Config.HadEverest) Row("Everest Max", "Mountain", DeviceKind.Teclado, _c.Connected, null, Theme.Button("Luces", () => Go("luces")), null);
        foreach (var g in hub.Gadgets)
        {
            var s = hub.States.FirstOrDefault(x => x.Name == g.Name); UIElement? control = null; string? note = null;
            if (g.Lights != LightKind.None)
            {
                control = LightChoice(g, "aparatos"); note = LightNote(g);
            }
            else if (g.Main) control = Theme.Button("Ajustes", () => Go(g.Kind == DeviceKind.Raton ? "raton" : "sonido"));
            Row(g.Name, g.Maker, g.Kind, true, s, control, note, hub.Firmware.Of(g.Id));
        }
        foreach (var s in hub.Others.States.Concat(hub.Others.Away.Where(x => x.Online))) Row(s.Name, "Bluetooth o mando", s.Kind, true, s, null, null);
        Add(list);
        Add(Theme.Card(Theme.Column(
            Theme.Setting("Logitech", new TextBlock(), "Ratones, teclados y auriculares con receptor Lightspeed, Unifying o Bolt, con cable o por Bluetooth. De los auriculares PRO X 2 y similares, la batería y el apagado automático."),
            Theme.Setting("Corsair", new TextBlock(), "Más de cien ratones y teclados, los Virtuoso, HS80, HS70 y Void. De los modelos anteriores a 2019 solo se manejan las luces."),
            Theme.Setting("Razer", new TextBlock(), "Ratones y teclados: batería, sensibilidad, frecuencia y luces."),
            Theme.Setting("ASUS", new TextBlock(), "Ratones ROG, TUF y ProArt: batería, sensibilidad, frecuencia y luces. Teclados ROG y TUF: luces tecla a tecla y, en los inalámbricos, batería. En pruebas."),
            Theme.Setting("SteelSeries", new TextBlock(), "La batería de los auriculares Arctis inalámbricos, y la batería y las luces de los ratones Aerox y Prime."),
            Theme.Setting("Fractal", new TextBlock(), "Los auriculares Scape: batería, luces, sus tres ecualizadores y oír tu propia voz. En pruebas."),
            Theme.Setting("Los demás", new TextBlock(), "La batería, si el aparato se la da a Windows, y el ecualizador en cualquier auricular.")), "Qué reconoce", "Conéctalo y aparece solo en menos de un minuto."));

        void Row(string name, string maker, DeviceKind kind, bool on, DeviceState? s, UIElement? control, string? note, FirmwareRecord? fw = null)
        {
            var g = new Grid { MinHeight = 112 }; g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(212) }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(new Portrait(kind, kind == DeviceKind.Teclado ? 72 : 88, on, LookOf(kind, name)) { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center });
            var t = Theme.Column(Theme.Text(name, 19, weight: FontWeights.SemiBold), Theme.Text((on ? "Conectado" : "Sin conectar") + (maker == "" ? "" : ", " + maker), 13, Theme.Dim)); t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(28, 16, 20, 16); Grid.SetColumn(t, 1); g.Children.Add(t);
            if (s is not null) { var bar = BatteryBar(s, 5); bar.Width = 120; t.Children.Add(Theme.With(Theme.Row(bar, Theme.With(Theme.Text((s.Charging ? "Cargando, " : "") + s.Short, 13), x => x.Margin = new Thickness(12, 0, 0, 0))), r => r.Margin = new Thickness(0, 8, 0, 0))); }
            if (note is not null) t.Children.Add(Theme.With(Theme.Text(note, 12.5, Theme.Dim), x => x.Margin = new Thickness(0, 8, 0, 0)));
            if (fw is not null) { t.Children.Add(FirmwareLine(fw, "Firmware ")); if (maker == "Logitech" && kind == DeviceKind.Raton) foreach (var (_, r) in hub.Firmware.Receivers) t.Children.Add(FirmwareLine(r, "Receptor ")); }
            else if (maker == "Bluetooth o mando" && Firmware.Elsewhere(kind, name) is { Length: > 0 } where) t.Children.Add(Theme.With(Theme.Text(where, 12.5, Theme.Dim), x => x.Margin = new Thickness(0, 8, 0, 0)));
            if (control is not null) { ((FrameworkElement)control).VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(control, 2); g.Children.Add(control); }
            if (kind is DeviceKind.Auriculares or DeviceKind.Mando or DeviceKind.Raton || kind == DeviceKind.Teclado && name != "Everest Max")
            {
                // A keyboard's own description says more than its size, so choosing its size again brings the guess back.
                string look = LookOf(kind, name); var pick = Theme.Combo(kind switch { DeviceKind.Mando => Desk.Pads, DeviceKind.Raton => BoardShape.Mice, DeviceKind.Teclado => BoardShape.Sizes, _ => Desk.Headphones }, kind == DeviceKind.Teclado ? look.Split(' ')[0] : look, v => { _c.Config.Looks = new(_c.Config.Looks) { [name] = kind == DeviceKind.Teclado && Desk.Look(kind, name) is { } guess && guess.Split(' ')[0] == v ? guess : v }; _c.SaveSoon(); Go("aparatos"); }); Theme.Name(pick, "Tipo de aparato");
                t.Children.Add(Theme.With(Theme.Row(Theme.With(Theme.Text("Dibujo", 13, Theme.Dim), x => x.Margin = new Thickness(0, 0, 12, 0)), pick), r => r.Margin = new Thickness(0, 10, 0, 0)));
            }
            list.Children.Add(new Border { Child = g, BorderBrush = Theme.Line, BorderThickness = new Thickness(0, list.Children.Count == 0 ? 0 : 1, 0, 0) });
        }
        list.Margin = new Thickness(0, 0, 0, 40);
    }

    /// <summary>What a device's lights do. The same on every page that has it.</summary>
    private FrameworkElement LightChoice(Gadget g, string page)
    {
        var hub = _c.Devices; string what = hub.LightsOf(g.Id); bool breathe = what.StartsWith("respirar"), colour = breathe || what.StartsWith('#'); string kind = breathe ? "respirar" : what == "#000000" ? "apagadas" : colour ? "color" : what, tint = breathe ? what[8..].Trim() : colour && what != "#000000" ? what : "#4CC38A";
        var ways = new List<(string, string)> { ("", "Su efecto"), ("color", "Un color") }; if (!g.Keeps) ways.Insert(1, ("seguir", "Como el teclado")); if (g.Kind != DeviceKind.Auriculares || g.Keeps) ways.Add(("respirar", "Un color que respira")); ways.Add(("arcoiris", "Arcoíris")); ways.Add(("apagadas", "Apagadas"));
        var pick = Theme.Combo(ways.ToArray(), kind, v => { hub.SetLights(g.Id, v switch { "color" => tint, "respirar" => "respirar " + tint, "apagadas" => "#000000", _ => v }); Go(page); }); Theme.Name(pick, "Luces de " + g.Name);
        return kind is "color" or "respirar" ? Theme.Row(Theme.With(Swatch(tint, v => hub.SetLights(g.Id, breathe ? "respirar " + v : v)), x => x.Margin = new Thickness(0, 0, 10, 0)), pick) : pick;
    }
    private string? LightNote(Gadget g) => g.Keeps ? "Se guarda dentro y sustituye al efecto que tuviera. Para volver a uno de su marca, usa Adjust Pro." : g.Maker == "Corsair" && _c.Devices.LightsOf(g.Id) != "" ? "Mientras Veletapp lleva sus luces, alguna tecla especial o botón extra puede no responder. Vuelve a «Su efecto» si lo notas." : null;
    private string LightHelp(Gadget g) => LightNote(g) ?? "«Como el teclado» sigue el efecto que tengas en Luces, también el ambilight.";

    /// <summary>The version it has and whether there is another.</summary>
    private static StackPanel FirmwareLine(FirmwareRecord r, string what)
    {
        string say = r.Old ? $"{what}{r.Version}. Hay uno nuevo: {r.Latest}" : r.Latest != "" ? $"{what}{r.Version}, al día" : r.Checked == default ? $"{what}{r.Version}" : $"{what}{r.Version}. Su fabricante no publica cuál es el último";
        var row = Theme.Row(Theme.Text(say, 13, r.Old ? Theme.Ink : Theme.Dim)); row.Margin = new Thickness(0, 8, 0, 0);
        if (r.Url != "" && (r.Old || r.Latest == "" && r.Checked != default)) row.Children.Add(Theme.With(Theme.Button(r.Old ? "Actualizar" : "Comprobar con su programa", () => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(r.Url) { UseShellExecute = true }), r.Old), b => { b.Margin = new Thickness(12, 0, 0, 0); b.Padding = new Thickness(11, 5, 11, 5); }));
        return row;
    }
}
