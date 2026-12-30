using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Veletapp.Core;
using Veletapp.Devices;
using Veletapp.Keyboard;
using Veletapp.Lighting;
using Veletapp.Sound;
using Veletapp.StreamDeck;

namespace Veletapp.UI;

internal sealed partial class MainWindow
{
    private void Add(UIElement e) => _page.Children.Add(e);
    private static string Pct(double v) => $"{v:0} %";

    // ---- luces -----------------------------------------------------------------------------

    private static readonly Dictionary<EffectKind, (string Icon, string Note)> EffectLook = new()
    {
        [EffectKind.Ambilight] = ("\uE7F4", "Sigue la pantalla"), [EffectKind.Musica] = ("\uE8D6", "Al ritmo del sonido"), [EffectKind.Ondas] = ("\uE945", "Desde cada tecla"), [EffectKind.Reactiva] = ("\uE815", "La tecla que pulsas"), [EffectKind.Tornado] = ("\uE72C", "Gira sobre el centro"), [EffectKind.Pintado] = ("\uE771", "Píntalas tú"),
        [EffectKind.Fuego] = ("\uECAD", "Llamas"), [EffectKind.Lluvia] = ("\uEB42", "Gotas que caen"), [EffectKind.Ola] = ("\uE81E", "Cruza el teclado"),
        [EffectKind.Respiracion] = ("\uE95E", "Aparece y se va"), [EffectKind.Fijo] = ("\uE790", "Quieto"), [EffectKind.EstadoPc] = ("\uE9D9", "CPU, gráfica y RAM"), [EffectKind.Apagado] = ("\uE7E8", "Sin luz"),
    };

    private void LightPage()
    {
        var l = _c.Active.Light;
        void Changed() { _c.ShowEffect(); _c.SaveSoon(); }

        var tiles = Even(4, Controller.Effects.Select(e => (UIElement)EffectTile(e.Kind, e.Name, EffectLook[e.Kind].Note, l.Effect == e.Kind, () => { l.Effect = e.Kind; Changed(); Go("luces"); }, 96)).ToList()); tiles.Margin = new Thickness(-6, 0, -6, 40);
        Add(tiles);

        var s = new StackPanel();
        if (!_c.Config.HadEverest)
            foreach (var g in _c.Devices.Gadgets.Where(g => g.Kind == Devices.DeviceKind.Teclado && g.Lights != Devices.LightKind.None))
                s.Children.Add(Theme.Setting(g.Name, LightChoice(g, "luces"), LightNote(g) ?? (_c.Devices.LightsOf(g.Id) == "seguir" ? "Sigue el efecto de esta página." : "Elige «Como el teclado» para que siga el efecto de esta página.")));
        s.Children.Add(Theme.Setting("Brillo", Theme.Slider(0, 100, _c.Config.Brightness, 5, Pct, v => _c.SetBrightness((int)v))));
        if (l.Effect == EffectKind.Pintado)
        {
            _keys.Pick = id => { if (_brush == "") l.Paint.Remove(id); else l.Paint[id] = _brush; Changed(); };
            s.Children.Add(Theme.Setting("Pincel", Swatch(_brush == "" ? "#FF7A2F" : _brush, v => _brush = v), "Elige un color y toca las teclas del dibujo."));
            s.Children.Add(Theme.Setting("Rellenar", Theme.Row(Theme.With(Theme.Button("Todas", () => { foreach (var k in KeyMap.Main.Concat(KeyMap.Pad)) l.Paint[k.Id] = _brush == "" ? "#FF7A2F" : _brush; Changed(); }), b => b.Margin = new Thickness(0, 0, 8, 0)),
                Theme.With(Theme.Button("Letras", () => { for (int k = 'A'; k <= 'Z'; k++) l.Paint[k] = _brush; l.Paint[192 - 6] = _brush; Changed(); }), b => b.Margin = new Thickness(0, 0, 8, 0)),
                Theme.With(Theme.Button("WASD", () => { foreach (int k in "WASD") l.Paint[k] = _brush; Changed(); }), b => b.Margin = new Thickness(0, 0, 8, 0)), Theme.Button("Borrar todo", () => { l.Paint.Clear(); Changed(); }))));
        }
        if (l.Effect is not (EffectKind.Fijo or EffectKind.EstadoPc or EffectKind.Apagado or EffectKind.Pintado))
            s.Children.Add(Theme.Setting(l.Effect == EffectKind.Ambilight ? "Rapidez" : "Velocidad", Theme.Slider(0, 100, l.Speed, 5, Pct, v => { l.Speed = (int)v; Changed(); }, onRelease: true),
                l.Effect == EffectKind.Ambilight ? "Baja: cambios suaves. Alta: respuesta inmediata." : null));
        if (l.Effect is not (EffectKind.Ambilight or EffectKind.EstadoPc or EffectKind.Apagado or EffectKind.Pintado))
        {
            var kinds = new List<(ColorKind, string)> { (ColorKind.Uno, "Un color"), (ColorKind.Dos, "Dos colores") }; if (l.Effect != EffectKind.Fuego) kinds.Add((ColorKind.Arcoiris, "Arcoíris"));
            s.Children.Add(Theme.Setting("Color", Theme.Combo(kinds.ToArray(), l.Colors, v => { l.Colors = v; Changed(); Go("luces"); })));
            if (l.Colors != ColorKind.Arcoiris) s.Children.Add(Theme.Setting(l.Colors == ColorKind.Dos ? "Primer color" : "Tono", Swatch(l.Color1, v => { l.Color1 = v; Changed(); })));
            if (l.Colors == ColorKind.Dos) s.Children.Add(Theme.Setting("Segundo color", Swatch(l.Color2, v => { l.Color2 = v; Changed(); })));
        }
        if (l.Effect == EffectKind.Ambilight)
        {
            var a = _c.Config.Ambilight.Default;
            s.Children.Add(Theme.Setting("Intensidad del color", Theme.Slider(1, 6, a.Saturation, 0.2, v => v.ToString("0.0"), v => { a.Saturation = v; _c.SaveSoon(); }), "1 es el color tal como sale en pantalla."));
            s.Children.Add(Theme.Setting("Realzar escenas oscuras", Theme.Slider(1, 8, a.MaxAutoGain, 0.5, v => $"x{v:0.0}", v => { a.MaxAutoGain = v; _c.SaveSoon(); })));
            s.Children.Add(Theme.Setting("Adaptarse a cada juego", Theme.Switch(_c.Config.Ambilight.ByKind, v => { _c.Config.Ambilight.ByKind = v; _c.SaveSoon(); }), "Más rápidas en los de disparos y carreras, más oscuras en los de terror, y sin los botones de abajo en los de estrategia."));
            s.Children.Add(Theme.Setting("Teclas fijas en los juegos", Theme.Switch(_c.Config.Ambilight.FixedKeys, v => { _c.Config.Ambilight.FixedKeys = v; _c.SaveSoon(); }), "En los juegos conocidos, sus teclas quedan de un color y el resto sigue la pantalla."));
        }
        s.Children.Add(Theme.Setting("Anillo lateral", Theme.Switch(_c.Config.Ring, v => { _c.Config.Ring = v; Changed(); }), "Las luces del borde copian las teclas que tienen al lado."));
        Add(Theme.Card(s, "Ajustes", $"Del perfil «{_c.Active.Name}»."));

        // Over any effect: figures on the F row.
        var c = _c.Config; var over = new StackPanel();
        for (int i = 0; i < 3; i++) { int n = i; over.Children.Add(Theme.Setting(new[] { "F1 a F4", "F5 a F8", "F9 a F12" }[i], Theme.Combo(Overlay.Figures, c.Bar[i], v => { c.Bar[n] = v; _c.SaveSoon(); }))); }
        Add(Theme.Card(over, "Datos en la fila de arriba", "Encima de cualquier efecto: cuantas más teclas encendidas, más alto. En rojo, atención."));
    }

    private string _brush = "#FF7A2F";

    private static Button Swatch(string hex, Action<string> set)
    {
        var dot = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(6), Background = Theme.B(Safe(hex)), Margin = new Thickness(0, 0, 10, 0) }; var t = Theme.Text(hex, 13, wrap: false);
        var b = new Button { Content = Theme.Row(dot, t), Padding = new Thickness(8, 6, 14, 6) };
        b.Click += (_, _) =>
        {
            Lighting.Rgb.TryParse(hex, out int now);
            using var d = new System.Windows.Forms.ColorDialog { FullOpen = true, Color = System.Drawing.Color.FromArgb(now >> 16 & 255, now >> 8 & 255, now & 255) };
            if (d.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
            hex = $"#{d.Color.R:X2}{d.Color.G:X2}{d.Color.B:X2}"; dot.Background = Theme.B(hex); t.Text = hex; set(hex);
        };
        return b;
        static string Safe(string h) => Lighting.Rgb.TryParse(h, out _) ? "#" + h.Trim().TrimStart('#') : "#000000";
    }

    // ---- teclas ----------------------------------------------------------------------------

    private readonly StackPanel _keyPanel = new(); private int _key;

    private void KeysPage()
    {
        _keys.Pick = PickKey; _keyPanel.Children.Clear();
        var dial = Theme.Row(Theme.With(Theme.Button("Dial a la izquierda", () => PickKey(KeyMap.DialLeft), icon: "\uE7A7"), b => b.Margin = new Thickness(0, 0, 10, 0)), Theme.Button("Dial a la derecha", () => PickKey(KeyMap.DialRight), icon: "\uE7A6"));
        dial.Margin = new Thickness(0, 0, 0, 14); Add(dial); Add(_keyPanel);
        if (_key != 0) PickKey(_key);
        else _keyPanel.Children.Add(Theme.Card(Theme.Text("Las teclas con un punto ya tienen una función propia. D1 a D4 son las teclas con pantalla: elige una para cambiar también su imagen.", color: Theme.Dim), "Ninguna tecla elegida"));
    }

    private static readonly (ActionKind, string)[] Kinds =
    {
        (ActionKind.Abrir, "Abrir programa, carpeta o web"), (ActionKind.Atajo, "Atajo de teclado"), (ActionKind.Texto, "Escribir un texto"), (ActionKind.Multimedia, "Multimedia"), (ActionKind.Macro, "Macro grabada"),
        (ActionKind.Sistema, "Función de Windows"), (ActionKind.Efecto, "Cambiar el efecto"), (ActionKind.Perfil, "Cambiar de perfil"), (ActionKind.Brillo, "Brillo de las luces"), (ActionKind.Sonido, "Cambiar el sonido"), (ActionKind.Dpi, "Sensibilidad del ratón"),
        (ActionKind.Discord, "Discord"), (ActionKind.Spotify, "Spotify"), (ActionKind.Obs, "OBS Studio"), (ActionKind.Microfono, "Silenciar el micrófono"), (ActionKind.Salida, "Cambiar la salida de sonido"), (ActionKind.VolumenApp, "Volumen de un programa"), (ActionKind.Script, "Ejecutar un script"),
        (ActionKind.Bloquear, "No hacer nada (bloquear)"),
    };

    private void PickKey(int id)
    {
        if (_at != "teclas") return;
        _key = id; _keys.Chosen = id; _keys.InvalidateVisual(); _keyPanel.Children.Clear();
        if (KeyMap.Find(id) is { Remap: 0 }) { _keyPanel.Children.Add(Theme.Card(Theme.Text("El teclado reserva esta tecla y no permite cambiarla.", color: Theme.Dim), KeyMap.NameOf(id))); return; }
        var p = _c.Active; bool own = p.Keys.ContainsKey(id); var now = _c.ActionFor(id);
        _keyPanel.Children.Add(Theme.Card(ActionEditor(now, own || (now is not null && p == _c.Config.General), a => { _c.SetKey(p, id, a); PickKey(id); }, id is not (KeyMap.DialLeft or KeyMap.DialRight)), KeyMap.NameOf(id),
            now is null ? "Ahora hace lo de siempre." : own ? $"Función propia en el perfil «{p.Name}»." : "Usa la función del perfil General."));
        if (id is >= KeyMap.Display1 and < KeyMap.Display1 + 4) _keyPanel.Children.Add(PictureCard(id - KeyMap.Display1));
    }

    /// <summary>Chooses what a key or a button does. Saving passes the action; going back to normal, null.</summary>
    private StackPanel ActionEditor(KeyAction? now, bool canReset, Action<KeyAction?> save, bool canHold = true)
    {
        var a = now?.Copy() ?? new KeyAction(); var s = new StackPanel(); var hold = new StackPanel(); var note = Theme.Text("", 13, Theme.Dim); note.Margin = new Thickness(0, 4, 0, 0);
        s.Children.Add(ActionPart(a, "Al pulsar"));
        if (canHold)
        {
            var kept = a.Hold ?? new KeyAction { Kind = ActionKind.Sistema };
            void Hold() { hold.Children.Clear(); if (a.Hold is { } h) hold.Children.Add(ActionPart(h, "Al mantener")); }
            s.Children.Add(Theme.Setting("Otra función al mantener", Theme.Switch(a.Hold is not null, v => { a.Hold = v ? kept : null; Hold(); }), "Se activa tras medio segundo. La de pulsar pasa a hacerse al soltar."));
            s.Children.Add(hold); Hold();
        }
        s.Children.Add(note);
        var buttons = Theme.Row(Theme.With(Theme.Button("Guardar", () =>
        {
            string? wrong = Wrong(a) ?? (a.Hold is { } h && Wrong(h) is { } w ? "Al mantener: " + w : null);
            if (wrong is not null) { note.Text = wrong; note.Foreground = Theme.Red; return; }
            save(a);
        }, true), b => b.Margin = new Thickness(0, 0, 10, 0)));
        if (canReset) buttons.Children.Add(Theme.Button("Volver a su función normal", () => save(null)));
        buttons.Margin = new Thickness(0, 10, 0, 6); s.Children.Add(buttons);
        return s;

        static string? Wrong(KeyAction a) => a.Kind switch
        {
            ActionKind.Abrir or ActionKind.Texto or ActionKind.Script when a.Value.Trim().Length == 0 => "Falta escribir qué quieres.",
            ActionKind.Atajo when ActionRunner.ParseShortcut(a.Value) is null => "Pulsa «Grabar» y haz la combinación, o escríbela así: Ctrl+Mayús+S.",
            ActionKind.Macro when a.Steps.Count == 0 => "Graba antes la macro.",
            _ => null,
        };
    }

    /// <summary>One job and its details, changed in place.</summary>
    private StackPanel ActionPart(KeyAction a, string title)
    {
        var s = new StackPanel(); var value = new StackPanel();
        s.Children.Add(Theme.Setting(title, Theme.Combo(Kinds, a.Kind, k => { a.Kind = k; a.Value = ""; a.Steps = new(); Value(); }, 280)));
        s.Children.Add(value); Value();
        return s;

        void Value()
        {
            value.Children.Clear();
            switch (a.Kind)
            {
                case ActionKind.Abrir:
                    var box = Theme.Box(a.Value, v => a.Value = v, 300);
                    value.Children.Add(Theme.Setting("Programa, archivo o dirección web", Theme.Row(box, Theme.With(Theme.Button("Buscar…", () =>
                    { var d = new Microsoft.Win32.OpenFileDialog { Filter = L.T("Programas y accesos directos|*.exe;*.lnk;*.bat|Todos los archivos|*.*") }; if (d.ShowDialog(this) == true) box.Text = $"\"{d.FileName}\""; }), b => b.Margin = new Thickness(8, 0, 0, 0)))));
                    break;
                case ActionKind.Atajo:
                    var sc = Theme.Box(a.Value, v => a.Value = v, 220);
                    value.Children.Add(Theme.Setting("Combinación", Theme.Row(sc, Record("Grabar", done => new ShortcutRecorder(done), r => sc.Text = ((ShortcutRecorder)r).Result))));
                    break;
                case ActionKind.Texto: value.Children.Add(Theme.Setting("Texto", Theme.Box(a.Value, v => a.Value = v, 380))); break;
                case ActionKind.Multimedia:
                    if (a.Value == "") a.Value = "play";
                    value.Children.Add(Theme.Setting("Función", Theme.Combo(ActionRunner.Media.Select(m => (m.Id, m.Name)).ToArray(), a.Value, v => a.Value = v))); break;
                case ActionKind.Macro:
                    var count = Theme.Text(Describe(a.Steps), color: Theme.Dim, wrap: false);
                    value.Children.Add(Theme.Setting("Pulsaciones", Theme.Row(count, Record("Grabar", done => new MacroRecorder(done), r => { a.Steps = ((MacroRecorder)r).Steps; count.Text = Describe(a.Steps); })), "Se repite tal cual, con sus pausas. Termina con «Parar»."));
                    break;
                case ActionKind.Efecto:
                    if (a.Value == "") a.Value = "siguiente";
                    value.Children.Add(Theme.Setting("Efecto", Theme.Combo(Controller.Effects.Select(e => (e.Kind.ToString(), e.Name)).Prepend(("siguiente", "El siguiente")).ToArray(), a.Value, v => a.Value = v))); break;
                case ActionKind.Perfil:
                    if (a.Value == "") a.Value = _c.Config.General.Name;
                    value.Children.Add(Theme.Setting("Perfil", Theme.Combo(_c.Config.Profiles.Select(x => (x.Name, x.Name)).ToArray(), a.Value, v => a.Value = v))); break;
                case ActionKind.Script:
                    var path = Theme.Box(a.Value, v => a.Value = v, 300);
                    value.Children.Add(Theme.Setting("Archivo", Theme.Row(path, Theme.With(Theme.Button("Buscar…", () =>
                    { var d = new Microsoft.Win32.OpenFileDialog { Filter = L.T("Scripts|*.py;*.ps1;*.bat;*.cmd;*.js;*.vbs|Todos los archivos|*.*") }; if (d.ShowDialog(this) == true) path.Text = $"\"{d.FileName}\""; }), b => b.Margin = new Thickness(8, 0, 0, 0))),
                        "Python, PowerShell, .bat o Node, sin ventana. Un script puede mandar en Veletapp: Veletapp.exe --orden efecto Fuego"));
                    break;
                case ActionKind.Spotify:
                    if (a.Value == "") a.Value = "play";
                    value.Children.Add(Theme.Setting("Función", Theme.Combo(Scripts.Spotify, a.Value.StartsWith("spotify:") ? "" : a.Value, v => a.Value = v, 240)));
                    value.Children.Add(Theme.Setting("O una lista", Theme.Box(a.Value.StartsWith("spotify:") ? a.Value : "", v => { if (v.Trim() != "") a.Value = SpotifyLink(v); }, 300), "Pega el enlace de «Compartir» de una lista o un álbum.")); break;
                case ActionKind.Discord:
                    if (a.Value == "") a.Value = "silenciar";
                    value.Children.Add(Theme.Setting("Función", Theme.Combo(Scripts.Discord.Select(x => (x.Id, x.Name)).ToArray(), a.Value, v => a.Value = v, 240), "Antes hay que grabar la tecla en Discord, una sola vez: está en Conexiones.")); break;
                case ActionKind.Obs:
                    if (a.Value == "") a.Value = "ToggleRecord";
                    value.Children.Add(Theme.Setting("Función", Theme.Combo(Core.Obs.Orders.Concat(_c.Obs.Scenes.Select(x => ("escena:" + x, "Escena: " + x))).Concat(_c.Obs.Inputs.Select(x => ("fuente:" + x, "Silenciar: " + x))).ToArray(), a.Value, v => a.Value = v, 280), _c.Obs.Connected ? null : "Conecta OBS en «Conexiones» para ver también tus escenas.")); break;
                case ActionKind.Salida:
                    value.Children.Add(Theme.Setting("Salida", Theme.Combo(Audio.Outputs().Select(x => (x.Name, x.Name)).Prepend(("", "La siguiente de la lista")).ToArray(), a.Value, v => a.Value = v, 320))); break;
                case ActionKind.VolumenApp:
                    if (!a.Value.Contains('|')) a.Value = "mute|Discord";
                    value.Children.Add(Theme.Setting("Programa", Theme.Combo(OpenPrograms().Append(a.Value.Split('|')[1]).Append("Discord").Append("Spotify").Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x).Select(x => (x, x)).ToArray(), a.Value.Split('|')[1], v => a.Value = a.Value.Split('|')[0] + "|" + v, 240)));
                    value.Children.Add(Theme.Setting("Qué hace", Theme.Combo(new[] { ("+", "Subir"), ("-", "Bajar"), ("mute", "Silenciar") }, a.Value.Split('|')[0], v => a.Value = v + "|" + a.Value.Split('|')[1]))); break;
                case ActionKind.Sistema:
                    if (a.Value == "") a.Value = "bloquear";
                    value.Children.Add(Theme.Setting("Función", Theme.Combo(ActionRunner.Commands, a.Value, v => a.Value = v, 280), "Apagar y reiniciar son inmediatos: van mejor en «Al mantener», para no hacerlo sin querer.")); break;
                case ActionKind.Sonido:
                    value.Children.Add(Theme.Setting("Sonido", Theme.Combo(SoundChoices("Automático"), a.Value, v => a.Value = v, 280))); break;
                case ActionKind.Dpi:
                    if (a.Value == "") a.Value = "siguiente";
                    value.Children.Add(Theme.Setting("Sensibilidad", Theme.Combo(new[] { ("siguiente", "Siguiente nivel"), ("+", "Subir un nivel"), ("-", "Bajar un nivel"), ("precision", "Precisión mientras se mantiene") }, a.Value, v => a.Value = v, 280), "Los niveles se eligen en la página Ratón.")); break;
                case ActionKind.Brillo:
                    if (a.Value == "") a.Value = "+";
                    value.Children.Add(Theme.Setting("Brillo", Theme.Combo(new[] { ("+", "Subir"), ("-", "Bajar") }, a.Value, v => a.Value = v))); break;
            }
        }
        static string Describe(List<MacroStep> s) => s.Count == 0 ? "Sin grabar" : $"{s.Count(x => x.Down)} teclas, {s.Sum(x => x.DelayMs) / 1000.0:0.0} s";
    }

    /// <summary>A button that records what is typed until it is pressed again (or the recorder says it has enough).</summary>
    private Button Record(string text, Func<Action, Recorder> make, Action<Recorder> done)
    {
        Recorder? r = null; Button b = null!;
        void Stop() { if (r is null) return; var x = r; r = null; PreviewKeyDown -= x.Down; PreviewKeyUp -= x.Up; _c.Recording = false; b.Content = Theme.Text(text, 13, wrap: false); b.Background = Theme.Raised; done(x); }
        b = Theme.Button(text, () =>
        {
            if (r is not null) { Stop(); return; }
            r = make(Stop); _c.Recording = true; PreviewKeyDown += r.Down; PreviewKeyUp += r.Up; b.Content = Theme.Text("Parar", 13, wrap: false); b.Background = Theme.Red;
        });
        b.Margin = new Thickness(8, 0, 0, 0); b.Unloaded += (_, _) => { if (r is not null) { PreviewKeyDown -= r.Down; PreviewKeyUp -= r.Up; r = null; _c.Recording = false; } };
        return b;
    }

    private abstract class Recorder { public abstract void Down(object s, KeyEventArgs e); public abstract void Up(object s, KeyEventArgs e); protected static int Vk(KeyEventArgs e) => KeyInterop.VirtualKeyFromKey(e.Key == Key.System ? e.SystemKey : e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key); }

    private sealed class ShortcutRecorder : Recorder
    {
        private readonly Action _done; private readonly List<string> _held = new(); public string Result = "";
        public ShortcutRecorder(Action done) => _done = done;
        public override void Down(object s, KeyEventArgs e) { e.Handled = true; if (ActionRunner.NameOfVk(Vk(e)) is { } n && !_held.Contains(n)) { _held.Add(n); Result = string.Join("+", _held); } }
        public override void Up(object s, KeyEventArgs e) { e.Handled = true; if (Result != "") _done(); }
    }

    private sealed class MacroRecorder : Recorder
    {
        private readonly Stopwatch _t = new(); public readonly List<MacroStep> Steps = new(); private readonly HashSet<int> _held = new();
        public MacroRecorder(Action _) { }
        public override void Down(object s, KeyEventArgs e) { e.Handled = true; int k = Vk(e); if (_held.Add(k)) Note(k, true); }
        public override void Up(object s, KeyEventArgs e) { e.Handled = true; int k = Vk(e); if (_held.Remove(k)) Note(k, false); }
        private void Note(int k, bool down) { Steps.Add(new MacroStep { Key = k, Down = down, DelayMs = Steps.Count == 0 ? 0 : (int)_t.ElapsedMilliseconds }); _t.Restart(); }
    }

    // ---- perfiles --------------------------------------------------------------------------

    private void ProfilesPage()
    {
        Add(Theme.Card(Theme.Setting("Cambiar solo según el programa", Theme.Switch(_c.Config.AutoProfiles, v => { _c.Config.AutoProfiles = v; _c.ProfilesEdited(); }), "Al volver al escritorio regresa el perfil General o el que hayas activado a mano.")));
        foreach (var p in _c.Config.Profiles.ToList())
        {
            bool general = p == _c.Config.General, active = p == _c.Active; var s = new StackPanel();
            string about = (active ? "Activo ahora. " : "") + $"{Controller.Effects.First(e => e.Kind == p.Light.Effect).Name}, {p.Keys.Count} teclas propias";
            // With many of them, only the ones being looked at are open.
            if (_c.Config.Profiles.Count > 3 && !active && _openProfile != p)
            {
                string where = p.Programs.Count == 0 ? "Sin programas" : string.Join(", ", p.Programs.Take(4)) + (p.Programs.Count > 4 ? $" y {p.Programs.Count - 4} más" : "");
                s.Children.Add(Theme.Setting(SoundPresets.Find(p.Sound)?.Name ?? "Automático", Theme.Row(Theme.With(Theme.Button("Editar", () => { _openProfile = p; Go("perfiles"); }), b => b.Margin = new Thickness(0, 0, 8, 0)), Theme.Button("Activar", () => _c.Select(p))), where));
                Add(Theme.Card(s, p.Name, about)); continue;
            }
            if (!general) s.Children.Add(Theme.Setting("Nombre", Theme.Box(p.Name, v => { if (v.Trim().Length > 0) { p.Name = v.Trim(); _c.SaveSoon(); } })));
            if (!general)
            {
                var programs = Theme.Box(string.Join(", ", p.Programs), v => { p.Programs = v.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList(); _c.SaveSoon(); });
                s.Children.Add(Theme.Setting("Programas que lo activan", programs, "Nombre del .exe sin la extensión, separados por comas."));
                var open = OpenPrograms(); var pick = Theme.Combo(open.Select(o => (o, o)).ToArray(), "", v => { if (!p.Programs.Contains(v, StringComparer.OrdinalIgnoreCase)) programs.Text = string.Join(", ", p.Programs.Append(v)); }, 260);
                s.Children.Add(Theme.Setting("Añadir uno que está abierto", pick));
            }
            s.Children.Add(Theme.Setting("Sonido", Theme.Combo(SoundChoices("Automático"), p.Sound, v => { p.Sound = v; _c.ProfileDevicesChanged(); }, 260), "Automático reconoce más de mil juegos y programas."));
            var dpis = new[] { 0, 400, 600, 800, 1000, 1200, 1600, 2000, 2400, 3000, 3200, 4000, 6400 }.Append(p.Dpi).Distinct().OrderBy(x => x).Select(x => (x, x == 0 ? "La habitual" : x + " DPI")).ToArray();
            s.Children.Add(Theme.Setting("Sensibilidad del ratón", Theme.Combo(dpis, p.Dpi, v => { p.Dpi = v; _c.ProfileDevicesChanged(); })));
            if (_c.Devices.MouseRates.Length > 0) s.Children.Add(Theme.Setting("Frecuencia del ratón", Theme.Combo(_c.Devices.MouseRates.Select(x => (x, x + " Hz")).Prepend((0, "La habitual")).ToArray(), p.Rate, v => { p.Rate = v; _c.ProfileDevicesChanged(); })));
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, general ? 0 : 10, 0, 0) };
            if (!active) row.Children.Add(Theme.With(Theme.Button("Activar", () => _c.Select(p), true), b => b.Margin = new Thickness(0, 0, 10, 0)));
            else row.Children.Add(Theme.With(Theme.Button("Editar sus luces", () => Go("luces")), b => b.Margin = new Thickness(0, 0, 10, 0)));
            row.Children.Add(Theme.With(Theme.Button("Guardar en un archivo…", () =>
            {
                var f = new Microsoft.Win32.SaveFileDialog { Filter = L.T("Perfil de Veletapp|*.veletapp"), FileName = string.Concat(p.Name.Split(System.IO.Path.GetInvalidFileNameChars())) }; if (f.ShowDialog(this) == true) System.IO.File.WriteAllText(f.FileName, Config.Export(p));
            }), b => b.Margin = new Thickness(0, 0, 10, 0)));
            if (!general) row.Children.Add(Theme.Button("Borrar", () => { if (Ask($"¿Borrar el perfil «{p.Name}» con sus luces y teclas?", "Veletapp", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes) { _c.Config.Profiles.Remove(p); _c.ProfilesEdited(); Go("perfiles"); } }));
            s.Children.Add(row);
            Add(Theme.Card(s, p.Name, about));
        }
        // ---- by game, and by kind of game
        var kinds = new WrapPanel(); var games = new WrapPanel(); string NameOf(Genres.Genre g) => L.T(g.Name); bool Has(Genres.Genre g) => _c.Config.Profiles.Any(x => x.Name == NameOf(g)); var missing = Genres.All.Where(g => !Has(g)).ToList();
        void Create(IEnumerable<Genres.Genre> which)
        {
            foreach (var g in which) { Genres.Claim(g, _c.Config.Profiles.Skip(1)); _c.Config.Profiles.Add(Genres.Make(g, NameOf(g), _c.Config.General, _c.Config.Profiles.SelectMany(x => x.Programs), _c.Devices.MouseRates, _paintGenres)); } _c.ProfilesEdited(); Go("perfiles");
        }
        foreach (var g in missing) { var b = Theme.Button(g.Name, () => Create(new[] { g })); b.ToolTip = L.T(g.Note); b.Margin = new Thickness(0, 0, 8, 8); kinds.Children.Add(b); }
        if (missing.Count > 1) { var b = Theme.Button("Crear todos", () => Create(missing), true); b.Margin = new Thickness(0, 0, 8, 8); kinds.Children.Add(b); }
        foreach (var g in Genres.Games.Where(g => !Has(g))) { var b = Theme.Button(g.Name, () => Create(new[] { g })); b.Margin = new Thickness(0, 0, 8, 8); games.Children.Add(b); }
        FrameworkElement Highlight() => Theme.Setting("Resaltar sus teclas", Theme.Switch(_paintGenres, v => { _paintGenres = v; Go("perfiles"); }), "Pinta las teclas que usa cada juego. Si no, siguen tus luces.");
        if (games.Children.Count > 0) Add(Theme.Card(Theme.Column(Highlight(), Theme.Text("Blanco para moverse, azul para habilidades, naranja para armas y objetos, verde para lo demás.", 13, Theme.Dim), Theme.With(games, k => k.Margin = new Thickness(0, 12, 0, 0))),
            "Crear para un juego", "Con las teclas que trae el juego de fábrica. Si otro perfil ya tenía ese juego, pasa al nuevo."));
        if (missing.Count > 0) Add(Theme.Card(Theme.Column(Highlight(), Theme.With(kinds, k => k.Margin = new Thickness(0, 12, 0, 0))),
            "Crear por tipo de juego", "Cada uno trae su sonido, la frecuencia del ratón y sus juegos ya puestos. Tu sensibilidad no se toca."));

        var link = Theme.Box("", _ => { }, 300); var said = Theme.Text("", 13, Theme.Dim);
        async void Bring(string url)
        {
            said.Text = "Descargando…";
            try { Take(Config.ImportProfile(await Net.Text(Net.Direct(url), 1_000_000))); } catch (Exception ex) { said.Text = "No se ha podido traer: " + ex.Message; }
        }
        var web = Theme.Column(Theme.Setting("Enlace del perfil", Theme.Row(link, Theme.With(Theme.Button("Traer", () => Bring(link.Text), true), b => b.Margin = new Thickness(8, 0, 0, 0))), "Un archivo .veletapp de GitHub, Gist o cualquier web."), said);
        if (Report.Repo != "")
        {
            string home = $"https://raw.githubusercontent.com/{Report.Repo}/main/Perfiles/"; var shared = new StackPanel(); web.Children.Add(shared);
            web.Children.Insert(0, Theme.Setting("Perfiles compartidos", Theme.Button("Ver", async () =>
            {
                shared.Children.Clear();
                try { foreach (var x in Genres.Catalogue(await Net.Text(home + "indice.txt", 1_000_000), _c.Devices.States.Select(d => d.Name))) shared.Children.Add(Theme.Setting(x.Name, Theme.Button("Traer", () => Bring(home + Uri.EscapeDataString(x.File))), x.Note)); }
                catch (Exception ex) { said.Text = "No se ha podido leer: " + ex.Message; }
            }), "Los que ha subido la gente, primero los de tus aparatos."));
        }
        Add(Theme.Card(web, "Traer de internet"));
        Add(Theme.Card(Theme.Column(
            Theme.Setting("Traer los perfiles de K2", Theme.Button("Importar", ImportK2), "Sus teclas y macros, incluidas las que K2 trajo de Base Camp."),
            Theme.Setting("Abrir un perfil guardado", Theme.Button("Elegir archivo…", () =>
            {
                var f = new Microsoft.Win32.OpenFileDialog { Filter = L.T("Perfil de Veletapp|*.veletapp") }; if (f.ShowDialog(this) != true) return;
                try { Take(Config.ImportProfile(System.IO.File.ReadAllText(f.FileName))); } catch (Exception ex) { Ask("No es un perfil válido: " + ex.Message, "Veletapp"); }
            }))), "Importar"));
        Add(Theme.Button("Nuevo perfil", () =>
        {
            int n = 1; string name; do name = L.T("Perfil " + ++n); while (_c.Config.Profiles.Any(x => x.Name == name));
            var l = _c.Active.Light; _c.Config.Profiles.Add(new Profile { Name = name, Light = new LightSettings { Effect = l.Effect, Speed = l.Speed, Colors = l.Colors, Color1 = l.Color1, Color2 = l.Color2, Paint = new(l.Paint) } }); _c.ProfilesEdited(); Go("perfiles");
        }, true, "\uE710"));
    }

    private Profile? _openProfile; private bool _paintGenres;

    /// <summary>Takes in a profile made by someone else.</summary>
    private void Take(Profile p)
    {
        int risky = Genres.Risky(p).Count();
        if (risky > 0 && Ask($"«{p.Name}» trae {risky} teclas o botones que abren programas, escriben o pulsan teclas solos. Acéptalos solo si te fías de quien lo hizo.\n\n¿Los dejo?", "Veletapp", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) Genres.Defuse(p);
        AddProfile(p); _openProfile = p; _c.ProfilesEdited(); Go("perfiles");
    }

    private void AddProfile(Profile p) { string name = p.Name; for (int n = 2; _c.Config.Profiles.Any(x => x.Name == p.Name); n++) p.Name = $"{name} ({n})"; _c.Config.Profiles.Add(p); }

    private void ImportK2()
    {
        try
        {
            if (!System.IO.File.Exists(K2Import.DefaultFile)) { Ask("No encuentro los datos de K2 en este usuario.", "Veletapp"); return; }
            var r = K2Import.Read(K2Import.DefaultFile); foreach (var p in r.Profiles) AddProfile(p); _c.ProfilesEdited(); Go("perfiles");
            Ask((r.Profiles.Count == 0 ? "K2 no tiene teclas que se puedan traer." : $"{r.Profiles.Count} perfiles y {r.Profiles.Sum(p => p.Keys.Count)} teclas importadas.") + (r.Skipped.Count > 0 ? "\n\nSin equivalente aquí: " + string.Join(", ", r.Skipped) : ""), "Veletapp");
        }
        catch (Exception ex) { Log.Write("[K2] " + ex); Ask("No se ha podido leer: " + ex.Message, "Veletapp"); }
    }

    /// <summary>The web address that Spotify shares, as the one its program opens.</summary>
    internal static string SpotifyLink(string s)
    {
        s = s.Trim(); int i = s.IndexOf("open.spotify.com/", StringComparison.OrdinalIgnoreCase); if (i < 0) return s;
        var p = s[(i + 17)..].Split('?')[0].Split('/', StringSplitOptions.RemoveEmptyEntries).Where(x => !x.StartsWith("intl-")).ToArray(); return "spotify:" + string.Join(":", p);
    }

    private static List<string> OpenPrograms()
    {
        var names = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var p in Process.GetProcesses()) using (p) try { if (p.MainWindowHandle != IntPtr.Zero && p.ProcessName is not ("Veletapp" or "explorer" or "TextInputHost" or "ApplicationFrameHost")) names.Add(p.ProcessName); } catch { }
        return names.ToList();
    }

    /// <summary>Asks the tray icons to redraw.</summary>
    public Action? Tray;

    /// <summary>The device's portrait beside its battery and what can be changed in it.</summary>
    private Border DeviceCard(DeviceKind kind, Gadget? g, DeviceState? d, string name, string missing, Action<StackPanel> settings)
    {
        bool on = g is not null; var s = new StackPanel(); s.Children.Add(Theme.Text(g?.Name ?? d?.Name ?? name, 26, weight: FontWeights.SemiBold));
        s.Children.Add(Theme.With(Theme.Text(on ? d is null ? "Conectado" : (d.Charging ? "Cargando, " : "Batería ") + d.Short : d is null ? missing : $"Apagado o en reposo. Último dato: {d.Short}.", 14, Theme.Dim), t => t.Margin = new Thickness(0, 3, 0, 12)));
        if (d is not null) { var bar = BatteryBar(d, 6); bar.Width = 240; bar.HorizontalAlignment = HorizontalAlignment.Left; bar.Margin = new Thickness(0, 0, 0, 16); s.Children.Add(bar); }
        var rows = new StackPanel(); if (on) settings(rows); s.Children.Add(Theme.Card(rows)); if (!on) s.MinHeight = 150;
        var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(240) }); grid.ColumnDefinitions.Add(new ColumnDefinition()); Grid.SetColumn(s, 1);
        grid.Children.Add(new Portrait(kind, 156, on, LookOf(kind, g?.Name ?? d?.Name ?? "")) { Lit = () => g is null ? null : _c.Devices.Lit(g.Name), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(10, 4, 0, 0) }); grid.Children.Add(s);
        return new Border { Child = grid, Margin = new Thickness(0, 0, 0, 20) };
    }

    // ---- lámparas --------------------------------------------------------------------------

    private void RoomPage()
    {
        var c = _c.Config; List<SmartLight> lights; lock (c.Lights) lights = c.Lights.ToList();
        var top = new StackPanel();
        top.Children.Add(Theme.Setting("Las lámparas siguen al teclado", Theme.Switch(c.SmartLightsOn, v => { c.SmartLightsOn = v; _c.SaveSoon(); }), "Con el efecto Ambilight, toman los colores de la pantalla."));
        var find = Theme.Button(_c.Room.Busy ? "Buscando…" : "Buscar lámparas", () => { _ = _c.Room.Search().ContinueWith(_ => _c.SaveSoon()); Go("casa"); }, true, "\uE721"); find.IsEnabled = !_c.Room.Busy; find.Margin = new Thickness(0, 8, 0, 8);
        top.Children.Add(find); if (_c.Room.Status != "") top.Children.Add(Theme.Text(_c.Room.Status, 13, Theme.Dim));
        Add(Theme.Card(top));
        foreach (var l in lights)
        {
            string brand = l.Brand switch { LightBrand.Hue => "Philips Hue", LightBrand.Xiaomi => "Xiaomi Yeelight", _ => "Govee" };
            var where = new WrapPanel { Margin = new Thickness(0, 2, 0, 8) }; foreach (var (zone, place) in new[] { (LightZone.Todo, "En la habitación"), (LightZone.Centro, "Detrás del monitor"), (LightZone.Izquierda, "A la izquierda"), (LightZone.Derecha, "A la derecha"), (LightZone.Encima, "Encima"), (LightZone.Debajo, "Debajo"), (LightZone.Tira, "Tira en el borde") })
            {
                bool here = l.Zone == zone; var b = Theme.Button(place, () => { l.Zone = zone; _c.SaveSoon(); Go("casa"); }, here); b.Margin = new Thickness(0, 0, 8, 8); where.Children.Add(b);
            }
            var s = Theme.Column(Theme.Setting(l.Name, Theme.Switch(l.On, v => { l.On = v; _c.SaveSoon(); }), brand + (l.On && _c.Room.ProblemOf(l) is { } p ? " · " + p : "")),
                Theme.Setting("Dónde está", Theme.Button("Probar", () => _c.Room.Test(l)), l.Zone == LightZone.Tira ? "Mirando a la pantalla. «Probar» enciende el principio en verde y el final en rojo." : "Mirando a la pantalla. «Probar» la hace parpadear en verde y azul."), where);
            if (l.Zone == LightZone.Tira)
            {
                var view = new RimView(_c, l, _c.SaveSoon) { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(-14, 6, 0, 6) }; _alive.Add(view); s.Children.Add(view);
                s.Children.Add(Theme.With(Theme.Text("Arrastra el punto verde a donde empieza la tira, en su cable, y el rojo a donde termina.", 13, Theme.Dim), t => t.Margin = new Thickness(0, 0, 0, 10)));
                void Put(double from, double to, bool reverse) { l.From = from; l.To = to; l.Reverse = reverse; view.InvalidateVisual(); _c.SaveSoon(); }
                s.Children.Add(Theme.Setting("Sentido", Theme.Button("Cambiar el sentido", () => Put(l.From, l.To, !l.Reverse)), "Si va del verde al rojo por el lado que no es."));
                s.Children.Add(Theme.Setting("Colocación habitual", Theme.Combo(new[] { ("", "Elegir"), ("todo", "Los cuatro lados"), ("arco", "Lados y arriba"), ("arriba", "Solo arriba"), ("abajo", "Lados y abajo") }, "", v =>
                {
                    if (v == "todo") Put(Rim.BottomLeft, Rim.BottomLeft, false); else if (v == "arco") Put(Rim.BottomLeft, Rim.BottomRight, false); else if (v == "arriba") Put(0, Rim.TopRight, false); else if (v == "abajo") Put(0, Rim.TopRight, true);
                }, 190)));
                if (l.Brand == LightBrand.Govee) s.Children.Add(Theme.Setting("Tramos de color", Theme.Slider(1, 60, Math.Clamp(l.Parts, 1, 60), 1, v => $"{v:0}", v => { l.Parts = (int)v; view.InvalidateVisual(); _c.SaveSoon(); }, onRelease: true), "Cuántos colores distintos muestra a la vez. Si no lo sabes, prueba con 10; con 1, toda la tira va igual."));
                else s.Children.Add(Theme.With(Theme.Text(l.Parts > 1 ? $"Muestra {l.Parts} colores a la vez." : "Este modelo muestra un solo color a la vez: el promedio de su recorrido.", 13, Theme.Dim), t => t.Margin = new Thickness(0, 8, 0, 0)));
            }
            s.Children.Add(Theme.With(Theme.Button("Quitar de la lista", () => { _c.Room.Remove(l); _c.SaveSoon(); }), b => b.Margin = new Thickness(0, 10, 0, 0)));
            Add(Theme.With(Theme.Card(s), b => b.Margin = new Thickness(0, 0, 0, 30)));
        }
        var ip = Theme.Box("", _ => { }, 150); var make = LightBrand.Govee; var wrong = Theme.Text("", 13, Theme.Red);
        Add(Theme.Card(Theme.Column(Theme.Setting("Dirección", Theme.Row(Theme.With(Theme.Combo(new[] { (LightBrand.Govee, "Govee"), (LightBrand.Xiaomi, "Yeelight") }, make, v => make = v), x => x.Margin = new Thickness(0, 0, 10, 0)), ip,
            Theme.With(Theme.Button("Añadir", () => { if (_c.Room.Add(make, ip.Text) is { } no) wrong.Text = no; else { _c.SaveSoon(); Go("casa"); } }), b => b.Margin = new Thickness(10, 0, 0, 0))), "La que sale en su app o en tu router, como 192.168.1.40."), wrong), "Añadir a mano", "Si la búsqueda no la encuentra."));
        Add(Theme.Card(Theme.Text("Philips Hue: pulsa el botón del puente la primera vez.\nXiaomi: solo las Yeelight, con «Control por LAN» activado en la app Yeelight.\nGovee: activa «Control por LAN» en los ajustes de la lámpara en su app (no todos los modelos lo tienen).\nSi Windows pregunta por el cortafuegos, permite las redes privadas.", 13, Theme.Dim), "Antes de buscar"));
    }

    // ---- extras ----------------------------------------------------------------------------

    // ---- juegos ----------------------------------------------------------------------------

    /// <summary>Lights that tell how the match is going, in the games that say.</summary>
    private void GamesPage()
    {
        var c = _c.Config;
        var games = new StackPanel(); var said = Theme.Text("", 13, Theme.Dim);
        games.Children.Add(Theme.Setting("Luces según la partida", Theme.Switch(c.GameLights, v => { c.GameLights = v; _c.SaveSoon(); }), "Vida, combustible o marcador en F1 a F12. Munición, maná, turbo o potencia en los números. Todo el teclado si te ciegan, te quemas o hay gol."));
        games.Children.Add(Theme.Setting("Counter-Strike 2 y Dota 2", Theme.Button("Preparar", () =>
        {
            try { var done = _c.Games.Prepare(); said.Text = done.Count == 0 ? "No los encuentro en Steam en este PC." : $"Listo: {string.Join(", ", done.Distinct())}. Reinicia el juego si está abierto." + (done.Contains("Dota 2") ? " En Dota 2 añade -gamestateintegration a sus parámetros de lanzamiento, en Steam." : ""); }
            catch (Exception ex) { said.Text = "No se ha podido preparar: " + ex.Message; }
        }), "Deja un archivo de texto en la carpeta del juego para que avise a Veletapp. Es el sistema oficial de Valve, no una trampa."));
        games.Children.Add(Theme.Setting("Rocket League", Theme.Button("Preparar", () =>
        {
            try { said.Text = _c.Games.PrepareRocket() ? "Listo: Rocket League. Reinicia el juego si está abierto." : "No encuentro Rocket League en este PC."; _c.SaveSoon(); }
            catch (Exception ex) { said.Text = "No se ha podido preparar: " + ex.Message; }
        }), "Activa en sus ajustes el sistema oficial de datos del juego. El turbo solo sale si el juego lo envía."));
        games.Children.Add(Theme.Setting("League of Legends", Theme.Text("No necesita nada", 13, Theme.Dim)));
        games.Children.Add(Theme.Setting("War Thunder", Theme.Text("No necesita nada", 13, Theme.Dim), "Avión: combustible, potencia y fuerza G. Tanque: tripulación y munición a mano."));
        games.Children.Add(said); if (_c.Games.Problem is { } trouble) said.Text = "Problema: " + trouble;
        Add(Theme.Card(games, "Partida en directo", "Solo pueden hacerlo los juegos que cuentan cómo va la partida."));
        var now = Theme.Text("", 13, Theme.Dim); games.Children.Add(now);
        Add(Theme.Card(Theme.Column(
            Theme.Setting("Color de la pantalla", Theme.Button("Luces", () => Go("luces")), "Ambilight funciona en cualquier juego."),
            Theme.Setting("Sonido, ratón y teclas", Theme.Button("Perfiles", () => Go("perfiles")), "Un perfil para cada juego o para cada tipo de juego.")), "En los demás juegos"));
        _live = () => now.Text = _c.Games.Now is { Health: < 0 } ? $"Recibiendo datos de {_c.Games.Heard}." : _c.Games.Now is { } g ? $"Recibiendo datos de {_c.Games.Heard}: vida {g.Health * 100:0} %." : _c.Games.Heard != "" ? $"Última partida: {_c.Games.Heard}." : "Todavía no ha llegado nada de ningún juego.";
        _live();
    }

    private void ExtrasPage()
    {
        var c = _c.Config; var s = new StackPanel(); var state = Theme.Text("", 13, Theme.Dim);
        s.Children.Add(Theme.Setting("Permitir la conexión", Theme.Switch(c.StreamDeck, v => { c.StreamDeck = v; _c.SaveSoon(); }), "Solo desde este PC y con una clave propia."));
        s.Children.Add(Theme.With(Theme.Button(DeckBridge.Installed ? "Volver a instalar el plugin" : "Instalar el plugin", () =>
        {
            try { _c.Deck.Install(); Ask("Plugin instalado. Cierra el programa Stream Deck desde su icono junto al reloj y vuelve a abrirlo: aparecerá la categoría Veletapp.", "Veletapp"); Go("extras"); }
            catch (Exception ex) { Ask("No se ha podido instalar: " + ex.Message, "Veletapp", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }, true, "\uE896"), b => { b.Margin = new Thickness(0, 8, 0, 10); b.IsEnabled = DeckBridge.StreamDeckPresent; }));
        s.Children.Add(state);
        Add(Theme.Card(s, "Stream Deck", "Teclas para efectos, perfiles, brillo, baterías y estado del PC."));

        var b5 = new StackPanel(); var obs = Theme.Text("", 13, Theme.Dim); var pass = new PasswordBox { Width = 220, Background = Theme.Raised, Foreground = Theme.Ink, BorderThickness = new Thickness(0), Padding = new Thickness(9, 7, 9, 7), CaretBrush = Theme.Green };
        pass.PasswordChanged += (_, _) => { c.Obs.Secret = Secret.Seal(pass.Password); _c.SaveSoon(); };
        b5.Children.Add(Theme.Setting("Conectar con OBS", Theme.Switch(c.Obs.On, v => { c.Obs.On = v; _c.SaveSoon(); }), "En OBS: Herramientas → Ajustes del servidor WebSocket → Habilitar."));
        b5.Children.Add(Theme.Setting("Contraseña del servidor", pass, c.Obs.Secret != "" ? "Guardada, cifrada para tu usuario de Windows. Escribe otra para cambiarla." : "La muestra OBS en esa misma ventana. Se guarda cifrada."));
        b5.Children.Add(Theme.Setting("Puerto", Theme.Box(c.Obs.Port.ToString(), v => { if (int.TryParse(v, out int n) && n is > 0 and < 65536) { c.Obs.Port = n; _c.SaveSoon(); } }, 90)));
        b5.Children.Add(obs); Add(Theme.Card(b5, "OBS Studio"));

        var dis = new StackPanel(); var sending = Theme.Text("En Discord: Ajustes de usuario → Atajos de teclado → Añadir un atajo. Elige la acción, pulsa «Grabar atajo», vuelve aquí y pulsa «Enviar». Tienes 4 segundos para volver a Discord. Es una sola vez por función.", 13, Theme.Dim); dis.Children.Add(sending);
        foreach (var (id, name, key) in Scripts.Discord)
            dis.Children.Add(Theme.Setting(name, Theme.Button("Enviar", async () => { sending.Text = "Vuelve a Discord y deja el atajo grabando…"; await System.Threading.Tasks.Task.Delay(4000); ActionRunner.Hold(key, true); await System.Threading.Tasks.Task.Delay(120); ActionRunner.Hold(key, false); sending.Text = $"Enviada la tecla {key} para «{name}»."; }), "Tecla " + key));
        Add(Theme.Card(dis, "Discord"));

        var o = new StackPanel(); var rgb = Theme.Text("", 13, Theme.Dim); var list = new StackPanel(); string shown = "";
        o.Children.Add(Theme.Setting("Usar OpenRGB", Theme.Switch(c.OpenRgb, v => { c.OpenRgb = v; _c.SaveSoon(); }), "Es opcional: ventiladores, RAM y gráfica no tienen un control directo seguro, así que para ellos hace falta ese programa gratuito."));
        o.Children.Add(rgb); o.Children.Add(list);
        Add(Theme.Card(o, "Ventiladores, RAM y gráfica"));
        _live = () =>
        {
            state.Text = !DeckBridge.StreamDeckPresent ? "No encuentro el programa Stream Deck de Elgato en este PC." : _c.Deck.Problem is { } p ? "Problema: " + p : _c.Deck.PluginConnected ? "Conectado." : DeckBridge.Installed ? "Plugin instalado, sin conectar todavía." : "Plugin sin instalar.";
            obs.Text = _c.Obs.Status + (_c.Obs.Connected ? (_c.Obs.Recording ? " · grabando" : "") + (_c.Obs.Streaming ? " · en directo" : "") : "");
            rgb.Text = _c.Rgb.Status; string now = string.Join("|", _c.Rgb.Devices.Select(d => d.Name)); if (now == shown) return;
            shown = now; list.Children.Clear();
            foreach (var d in _c.Rgb.Devices.Where(d => !OpenRgb.IsOurKeyboard(d.Name)))
                list.Children.Add(Theme.Setting(d.Name, Theme.Switch(!c.OpenRgbSkip.Contains(d.Name), v => { c.OpenRgbSkip = c.OpenRgbSkip.Where(n => n != d.Name).Concat(v ? Array.Empty<string>() : new[] { d.Name }).ToList(); _c.SaveSoon(); }), $"{d.Leds} luces"));
        };
        _live();
    }

    // ---- ajustes ---------------------------------------------------------------------------

    private void SettingsPage()
    {
        var c = _c.Config;
        Add(Theme.Card(Theme.Column(
            Theme.Setting("Abrir al iniciar Windows", Theme.Switch(Autostart.On, v => Autostart.On = v)),
            Theme.Setting("Empezar escondida junto al reloj", Theme.Switch(c.StartHidden, v => { c.StartHidden = v; _c.SaveSoon(); }), "Solo cuando la abre Windows."),
            Theme.Setting("Consultar internet", Theme.Row(Theme.With(Theme.Button("Mirar ahora", () => { _c.Devices.Firmware.Check(true); Go("aparatos"); }), b => b.Margin = new Thickness(0, 0, 14, 0)), Theme.Switch(c.Online, v => { c.Online = v; _c.SaveSoon(); })), "Una vez al día, si hay firmware nuevo para tus aparatos u otra versión de Veletapp, y las mediciones de tus auriculares. No envía datos tuyos."),
            Theme.Setting("Idioma", Theme.Combo(L.All.Prepend(("", "El de Windows")).ToArray(), c.Language, Speak))), "Inicio"));
        var board = Theme.Column(
            Theme.Setting("Teclado numérico", Theme.Combo(new[] { (0, "Automático"), (1, "A la derecha"), (2, "A la izquierda") }, c.PadAuto ? 0 : c.PadOnRight ? 1 : 2, v => { c.PadAuto = v == 0; if (v != 0) c.PadOnRight = v == 1; _c.ShowEffect(); _c.SaveSoon(); })),
            Theme.Setting("Luces de Bloq Mayús y Bloq Num", Theme.Switch(c.Indicators, _c.SetIndicators)));
        LegendSettings(board); Add(Theme.Card(board, "Teclado"));
        if (_c.GameKeys() is int mask)
        {
            var g = new StackPanel(); int now = mask;
            foreach (var (bit, name) in new[] { (4, "Tecla Windows"), (2, "Alt + F4"), (8, "Alt + Tab"), (1, "Mayús + Tab") })
                g.Children.Add(Theme.Setting(name, Theme.Switch((mask & bit) != 0, v => { now = v ? now | bit : now & ~bit; _c.SetGameKeys(now); })));
            Add(Theme.Card(g, "Modo juego", "Lo que bloquea el teclado con el modo juego puesto. Se activa con Fn + Pausa."));
        }
        Add(Theme.Card(Theme.Column(
            Theme.Setting("Cerrar K2 y Base Camp", Theme.Button("Cerrar ahora", () => Controller.CloseRivals()), "Hasta el próximo reinicio."),
            Theme.Setting("Servicio de Base Camp", Theme.Row(Theme.With(Theme.Button("Que no arranque solo", () => Controller.CloseRivals(true)), b => b.Margin = new Thickness(0, 0, 8, 0)), Theme.Button("Dejarlo como estaba", () => Controller.CloseRivals(false))), "No desinstala nada. Windows pide permiso."),
            Theme.Setting("Reiniciar el teclado", Theme.Button("Reiniciar", _c.RestartKeyboard), "Como desenchufarlo un momento."),
            Theme.Setting("Valores de fábrica", Theme.Button("Restablecer…", async () =>
            {
                if (Ask("Se borran del teclado las imágenes, los perfiles y los ajustes que guardó Base Camp o K2. Los de Veletapp se conservan. No se puede deshacer.\n\n¿Restablecerlo?", "Veletapp", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                    Ask(await _c.FactoryReset() ? "Teclado restablecido." : "El teclado no lo ha confirmado.", "Veletapp");
            }))), "Si el teclado no obedece"));
        Add(Theme.Card(Theme.Column(
            Theme.Setting("Apagar las luces con la pantalla", Theme.Switch(c.OffWithScreen, v => { c.OffWithScreen = v; _c.SaveSoon(); }), "También al bloquear Windows."),
            Theme.Setting("Apagarlas si no hay nadie", Theme.Combo(new[] { (0, "Nunca"), (5, "5 minutos"), (10, "10 minutos"), (15, "15 minutos"), (30, "30 minutos"), (60, "1 hora") }, c.OffAfterMinutes, v => { c.OffAfterMinutes = v; _c.SaveSoon(); }), "Cuenta el ratón y el teclado, pero no el mando.")), "Apagado"));
        var temp = Theme.Text("", 12.5, Theme.Dim);
        Add(Theme.Card(Theme.Column(
            Theme.Setting("Avisar si la gráfica se calienta", Theme.Switch(c.GpuAlert, v => { c.GpuAlert = v; _c.SaveSoon(); }), "La fila F1-F12 parpadea en rojo sobre cualquier efecto."),
            Theme.Setting("A partir de", Theme.Slider(60, 95, c.GpuAlertTemp, 1, v => $"{v:0} °C", v => { c.GpuAlertTemp = (int)v; _c.SaveSoon(); })), temp), "Temperatura"));
        var said = Theme.Text("", 13, Theme.Dim);
        var help = new StackPanel();
        help.Children.Add(Theme.Setting("Informe para pedir ayuda", Theme.Button("Copiar", () => { try { Clipboard.SetText(Report.Build(_c)); said.Text = "Copiado. No lleva tu nombre, los programas que usas ni los nombres de tus dispositivos Bluetooth."; } catch (Exception ex) { said.Text = "No se ha podido copiar: " + ex.Message; } }), "Los aparatos que reconoce y el registro de hoy, sin datos personales."));
        if (Report.Repo != "") help.Children.Add(Theme.Setting("Página del proyecto", Theme.Button("Abrir GitHub", () => Process.Start(new ProcessStartInfo("https://github.com/" + Report.Repo) { UseShellExecute = true })), "Versiones nuevas, dudas y fallos."));
        help.Children.Add(Theme.Setting("Carpeta de datos", Theme.Button("Abrir", () => Process.Start(new ProcessStartInfo(Paths.Data) { UseShellExecute = true })), "Tus ajustes, imágenes y registro. Cópiala para llevártelos a otro PC.")); help.Children.Add(said);
        help.Children.Insert(0, Theme.Setting("Primeros pasos", Theme.Button("Abrir", () => Go("bienvenida")), "La página que salió la primera vez."));
        help.Children.Insert(0, VersionSetting()); Add(Theme.Card(help, "Ayuda"));
        _live = () => temp.Text = _c.Pc.Read().GpuTemp is double t ? $"Ahora mismo: {t:0} °C" : "Sin datos: " + (_c.Pc.GpuProblem ?? "esperando");
        _live();
    }
}
