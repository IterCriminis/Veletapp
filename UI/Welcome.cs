using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Veletapp.Core;
using Veletapp.Devices;

namespace Veletapp.UI;

internal sealed partial class MainWindow
{
    /// <summary>Other makers' programs that use the same devices, by their processes.</summary>
    private static readonly (string Name, string[] Processes)[] Others =
        { ("Logitech G HUB", new[] { "lghub", "lghub_agent", "lghub_system_tray" }), ("Corsair iCUE", new[] { "iCUE" }), ("Razer Synapse", new[] { "RazerAppEngine", "Razer Synapse 3" }), ("SteelSeries GG", new[] { "SteelSeriesGG", "SteelSeriesEngine" }), ("ASUS Armoury Crate", new[] { "ArmouryCrate", "ArmouryCrate.UserSessionHelper" }) };

    private static List<Process> Running(string[] names) => names.SelectMany(Process.GetProcessesByName).ToList();

    /// <summary>The first page a new person sees: what has been found, what gets in the way and what to bring along.</summary>
    private void WelcomePage()
    {
        _at = ""; _live = null; _alive.Clear(); _keys.Pick = null; _page.Children.Clear(); _scene.Visibility = Visibility.Visible; _hero.Visibility = Visibility.Collapsed; _scroll.ScrollToTop();
        foreach (var b in _nav.Values) { b.Background = Theme.Clear; ((TextBlock)b.Content).Foreground = Theme.Dim; }
        _title.Text = "Te damos la bienvenida"; _subtitle.Text = "Tres cosas y listo. Todo se puede cambiar después.";
        var c = _c.Config; var top = new Border { Height = 96 }; Add(top);

        Add(Theme.Card(Theme.Setting("Idioma", Theme.Combo(L.All.Prepend(("", "El de Windows")).ToArray(), c.Language, Speak))));

        var found = new StackPanel(); Add(Theme.Card(found, "Tus aparatos", "Lo que Veletapp reconoce ahora mismo. Enciende o enchufa el que falte y aparecerá aquí."));
        var busy = new StackPanel(); var busyCard = Theme.Card(busy, "Programas que estorban", "Dos programas a la vez se pelean por el mismo aparato. Se cierran hasta el próximo reinicio y no se desinstala nada."); Add(busyCard);

        if (File.Exists(K2Import.DefaultFile)) Add(Theme.Card(Theme.Setting("Traer las teclas y macros de K2", Theme.Button("Importar", ImportK2), "También las que K2 trajo de Base Camp."), "Lo que ya tenías"));

        var own = new StackPanel();
        own.Children.Add(Theme.Setting("Abrir al iniciar Windows", Theme.Switch(Autostart.On, v => Autostart.On = v)));
        LegendSettings(own);
        Add(Theme.Card(own, "A tu gusto"));
        Add(Theme.With(Theme.Button("Empezar", () => { c.Welcomed = true; _c.SaveSoon(); Go("inicio"); }, true), b => { b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 4, 0, 40); }));

        string shown = "?", closed = "?";
        _live = () =>
        {
            var here = new List<(DeviceKind Kind, string Name, string Note)>(); if (_c.Connected) here.Add((DeviceKind.Teclado, "Everest Max", "Teclado"));
            foreach (var g in _c.Devices.Gadgets) here.Add((g.Kind, g.Name, g.Maker)); foreach (var s in _c.Devices.States.Where(s => s.Online)) if (here.All(h => h.Name != s.Name)) here.Add((s.Kind, s.Name, s.Short));
            string now = string.Join("|", here);
            if (now != shown)
            {
                shown = now; found.Children.Clear(); if (here.Count == 0) found.Children.Add(Theme.Text("Buscando…", 14, Theme.Dim));
                foreach (var h in here) found.Children.Add(Theme.Setting(h.Name, Theme.Icon(Glyph(h.Kind), 20, Theme.Green), h.Note));
            }
            var open = Others.Where(o => { var r = Running(o.Processes); foreach (var p in r) p.Dispose(); return r.Count > 0; }).Select(o => o.Name).ToList(); bool rival = _c.Rival is not null || _c.Meddler; now = string.Join("|", open) + rival; if (now == closed) return;
            closed = now; busy.Children.Clear(); busyCard.Visibility = open.Count > 0 || rival ? Visibility.Visible : Visibility.Collapsed;
            if (rival) busy.Children.Add(Theme.Setting(_c.Rival ?? "Base Camp", Theme.Button("Cerrar", () => Controller.CloseRivals()), "Windows te pedirá permiso."));
            foreach (string name in open) busy.Children.Add(Theme.Setting(name, Theme.Button("Cerrar", () => Close(name)), "Si se abre solo con Windows, quítalo del inicio en sus ajustes."));
        };
        _live();

        void Close(string name)
        {
            foreach (var p in Running(Others.First(o => o.Name == name).Processes)) using (p) try { p.Kill(); Log.Write("[Inicio] cerrado " + p.ProcessName); } catch (Exception ex) { Log.Write($"[Inicio] {name}: {ex.Message}"); }
            closed = "?";
        }
    }

    /// <summary>Whose legends the keyboard has, and its shape.</summary>
    private void LegendSettings(Panel to)
    {
        var c = _c.Config; if (!c.HadEverest) return;
        to.Children.Add(Theme.Setting("Letras del teclado", Theme.Combo(Keyboard.Legends.Installed.Select(l => l).Prepend(("", "Las de Windows")).DistinctBy(l => l.Item1).ToArray(), c.Legends, v => { c.Legends = v; _c.ApplyLegends(); _c.SaveSoon(); }), "Lo que se ve en el dibujo. Salen los idiomas de teclado que tienes en Windows."));
        to.Children.Add(Theme.Setting("Forma del teclado", Theme.Combo(new[] { (0, "Automática"), (1, "Intro alto (Europa)"), (2, "Intro tumbado (EE. UU.)") }, c.Shape, v => { c.Shape = v; _c.ApplyLegends(); _c.SaveSoon(); })));
    }

    /// <summary>The newer version, if there is one, and the button that brings it.</summary>
    private FrameworkElement VersionSetting()
    {
        var u = _c.Updates;
        return u.New is { } n
            ? Theme.Setting($"Hay una versión nueva: {n.Version}", u.Working ? Theme.Text("Trabajando…", 13, Theme.Dim) : Theme.Row(Theme.With(Theme.Button("Qué trae", () => Process.Start(new ProcessStartInfo(n.Page) { UseShellExecute = true })), b => b.Margin = new Thickness(0, 0, 8, 0)), Theme.Button("Actualizar", ((App)Application.Current).Update, true)), u.Status != "" ? u.Status : "Se descarga de GitHub, se comprueba y Veletapp se vuelve a abrir. Tus ajustes se conservan.")
            : Theme.Setting("Versión " + Updater.Mine, Theme.Button("Buscar otra", () => _ = u.Check()), u.Status != "" ? u.Status : "Se mira una vez al día si está activado «Consultar internet».");
    }
}
