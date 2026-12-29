using System;
using System.Collections.Generic;
using System.Linq;
using Veletapp.Sound;

namespace Veletapp.Core;

/// <summary>Ready-made profiles for a kind of game: sound, mouse, and the keys that kind uses.</summary>
internal static class Genres
{
    /// <param name="Quick">Games where the mouse's fastest rate is worth its battery.</param>
    internal sealed record Genre(string Sound, string Name, string Note, bool Quick, string Color, string Keys);
    internal static readonly Genre[] All =
    {
        new("fps", "FPS competitivo", "Pasos por delante, ratón al máximo", true, "#FF6B57", "WASD RGQEFVC 12345"), new("fpsacc", "FPS de campaña", "Disparos con cuerpo", true, "#FF8A3C", "WASD REFGQ 1234"), new("royale", "Battle royale", "Pasos y disparos lejanos", true, "#F2C14E", "WASD REFGMXC 12345"),
        new("rpg", "Rol (RPG)", "Música y diálogos, ratón en ahorro", false, "#8D62F0", "WASD EFIJMQR 1234"), new("arpg", "ARPG y hack and slash", "Golpes, hechizos y botín", false, "#C94A5A", "QWER 12345 ISMT"), new("rts", "Estrategia", "Voces y alertas claras", false, "#38B6EA", "ABSHPQWERT 1234567890"),
        new("moba", "MOBA", "Habilidades y avisos", true, "#4CC38A", "QWERDFB 1234567"), new("mmo", "MMO", "Voces delante", false, "#D2C75A", "WASD QERTF 1234567890"), new("terror", "Terror", "Susurros y crujidos", false, "#9A4F86", "WASD EFRIC"),
        new("carreras", "Carreras", "Motor y neumáticos", false, "#E5443B", "WASD QERC"), new("simulacion", "Simulación y vuelo", "Motores y radio", false, "#5B7CF5", "WASD QEGFBTV"), new("superviv", "Supervivencia y mundo abierto", "Entorno y amenazas", false, "#2F9A6C", "WASD EFIRTC 123456"),
        new("cine", "Cine y series", "Diálogos claros, ratón en ahorro", false, "#6A5AA8", ""),
    };

    /// <summary>A profile like the person's usual one, tuned for the genre. Sensitivity is left alone:
    /// changing it behind someone's back ruins their aim.</summary>
    internal static Profile Make(Genre g, string name, Profile like, IEnumerable<string> taken, int[] rates, bool paint)
    {
        var used = new HashSet<string>(taken, StringComparer.OrdinalIgnoreCase); var l = like.Light;
        var p = new Profile { Name = name, Sound = g.Sound, Programs = SoundPresets.ProgramsOf(g.Sound).Where(x => !used.Contains(x)).ToList(), Light = new LightSettings { Effect = l.Effect, Speed = l.Speed, Colors = l.Colors, Color1 = l.Color1, Color2 = l.Color2, Paint = new(l.Paint) } };
        // Asleep, the mouse doesn't say its rates; all of them have this one.
        if (!g.Quick && (rates.Length == 0 || rates.Contains(1000))) p.Rate = 1000;
        if (paint && g.Keys != "")
        {
            p.Light.Effect = EffectKind.Pintado; p.Light.Paint = new();
            foreach (var k in Keyboard.KeyMap.Main.Concat(Keyboard.KeyMap.Pad)) p.Light.Paint[k.Id] = "#10182B";
            foreach (char c in g.Keys) if (c != ' ') p.Light.Paint[c] = g.Color;
        }
        return p;
    }

    /// <summary>The list of shared profiles: "file|name|device|note" a line, those for what is connected first.</summary>
    internal static List<(string File, string Name, string Note)> Catalogue(string text, IEnumerable<string> devices)
    {
        var mine = devices.ToArray(); bool Mine(string d) => d != "" && mine.Any(m => m.Contains(d, StringComparison.OrdinalIgnoreCase));
        return text.Split('\n').Select(l => l.Trim().Split('|')).Where(p => p.Length >= 4 && p[0].EndsWith(".veletapp") && !p[0].Contains("..")).OrderBy(p => Mine(p[2].Trim()) ? 0 : p[2].Trim() == "" ? 1 : 2).Select(p => (p[0].Trim(), p[1].Trim(), (p[2].Trim() == "" ? "" : p[2].Trim() + ". ") + p[3].Trim())).ToList();
    }

    /// <summary>Jobs in a profile from elsewhere that could do anything on this PC.</summary>
    internal static IEnumerable<KeyAction> Risky(Profile p)
    {
        static bool Bad(KeyAction? a) => a?.Kind is ActionKind.Abrir or ActionKind.Script or ActionKind.Macro or ActionKind.Texto or ActionKind.Atajo;
        return p.Keys.Values.Concat(p.Buttons.Values).Where(a => Bad(a) || Bad(a.Hold));
    }
    internal static void Defuse(Profile p)
    {
        var bad = Risky(p).ToHashSet(); foreach (var d in new[] { p.Keys, p.Buttons }) foreach (int k in d.Where(x => bad.Contains(x.Value)).Select(x => x.Key).ToList()) d.Remove(k);
    }
}
