using System;
using System.Collections.Generic;
using System.Linq;
using Veletapp.Sound;

namespace Veletapp.Core;

/// <summary>Ready-made profiles for a kind of game: sound, mouse, and the keys that kind uses.</summary>
internal static class Genres
{
    /// <param name="Quick">Games where the mouse's fastest rate is worth its battery.</param>
    internal sealed record Genre(string Sound, string Name, string Note, bool Quick, string Color, string Keys)
    {
        /// <summary>For one game alone: its programs, and its keys as it comes from the shop.</summary>
        public string[] Programs { get; init; } = Array.Empty<string>(); public (string Color, int[] Keys)[] Groups { get; init; } = Array.Empty<(string, int[])>();
    }
    internal static readonly Genre[] All =
    {
        new("fps", "FPS competitivo", "Pasos por delante, ratón al máximo", true, "#FF6B57", "WASD RGQEFVC 12345"), new("fpsacc", "FPS de campaña", "Disparos con cuerpo", true, "#FF8A3C", "WASD REFGQ 1234"), new("royale", "Battle royale", "Pasos y disparos lejanos", true, "#F2C14E", "WASD REFGMXC 12345"),
        new("rpg", "Rol (RPG)", "Música y diálogos, ratón en ahorro", false, "#8D62F0", "WASD EFIJMQR 1234"), new("arpg", "ARPG y hack and slash", "Golpes, hechizos y botín", false, "#C94A5A", "QWER 12345 ISMT"), new("rts", "Estrategia", "Voces y alertas claras", false, "#38B6EA", "ABSHPQWERT 1234567890"),
        new("moba", "MOBA", "Habilidades y avisos", true, "#4CC38A", "QWERDFB 1234567"), new("mmo", "MMO", "Voces delante", false, "#D2C75A", "WASD QERTF 1234567890"), new("terror", "Terror", "Susurros y crujidos", false, "#9A4F86", "WASD EFRIC"),
        new("carreras", "Carreras", "Motor y neumáticos", false, "#E5443B", "WASD QERC"), new("simulacion", "Simulación y vuelo", "Motores y radio", false, "#5B7CF5", "WASD QEGFBTV"), new("superviv", "Supervivencia y mundo abierto", "Entorno y amenazas", false, "#2F9A6C", "WASD EFIRTC 123456"),
        new("cine", "Cine y series", "Diálogos claros, ratón en ahorro", false, "#6A5AA8", ""),
    };

    private const int Space = 32, Shift = 160, Ctrl = 162; private const string LeftShift = "\u00A0", F1toF8 = "pqrstuvw";       // their key numbers, as if letters
    /// <summary>White moves, blue is what the character can do, orange what it carries, green the rest.</summary>
    private static Genre Game(string name, string sound, bool quick, string programs, string move, string skills, string gear, string rest, params int[] moveToo)
    {
        static int[] K(string s) => s.Select(c => (int)c).ToArray();
        return new(sound, name, "", quick, "", "") { Programs = programs.Split('|'), Groups = new[] { ("#DCE6FF", K(move).Concat(moveToo).ToArray()), ("#3D8BFF", K(skills)), ("#FFA53D", K(gear)), ("#3DDC84", K(rest)) } };
    }
    internal static readonly Genre[] Games =
    {
        Game("Counter-Strike 2", "fps", true, "cs2", "WASD", "", "12345G", "REBFQ", Space, Ctrl, Shift),
        Game("League of Legends", "moba", true, "League of Legends", "", "QWER", "DF1234567", "BASP"),
        Game("Dota 2", "moba", true, "dota2", "", "QWERDF", "ZXCVBN", "ASH"),
        Game("VALORANT", "fps", true, "VALORANT-Win64-Shipping", "WASD", "CQEX", "1234G", "RFB", Space, Ctrl, Shift),
        Game("Fortnite", "royale", true, "FortniteClient-Win64-Shipping", "WASD", "", "123456", "ERM", Space, Ctrl, Shift),
        Game("Apex Legends", "royale", true, "r5apex|r5apex_dx12", "WASD", "QZ", "1234G", "ERV", Space, Ctrl, Shift),
        Game("Overwatch", "fps", true, "Overwatch", "WASD", "EQ" + LeftShift, "12", "RFV", Space, Ctrl),
        Game("Rocket League", "carreras", true, "RocketLeague", "WASD", " " + LeftShift, "", ""),
        Game("Diablo IV", "arpg", false, "Diablo IV|Diablo_IV", "", "1234", "Q", "TZFRE", Space, Shift),
        Game("Diablo III", "arpg", false, "Diablo III|Diablo III64", "", "1234", "Q", "T", Shift),
        Game("Diablo II Resurrected", "arpg", false, "D2R", "", F1toF8, "1234", "WR", Shift, Ctrl),
        Game("Path of Exile 1 y 2", "arpg", false, "PathOfExile|PathOfExileSteam|PathOfExile_x64|PathOfExile_x64Steam", "", "QWERT", "12345", "", Space),
        Game("Last Epoch", "arpg", false, "Last Epoch|LastEpoch", "", "QWER", "1", "P"),
        Game("Grim Dawn", "arpg", false, "Grim Dawn", "", "1234567890", "RE", "WL"),
        Game("Hades 1 y 2", "arpg", false, "Hades|Hades2", "WASD", "QF", "", "E", Space),
        Game("PUBG", "royale", true, "TslGame", "WASD", "", "12345G", "RFBM", Space, Ctrl, Shift),
        Game("Rust", "superviv", false, "RustClient", "WASD", "", "123456", "ERG", Space, Ctrl, Shift),
        Game("Left 4 Dead 2", "fpsacc", true, "left4dead2", "WASD", "", "12345", "ERFQ", Space, Ctrl, Shift),
        Game("War Thunder", "simulacion", false, "aces", "WASDQE", "", "12", "FGHJ", Shift, Ctrl),
        Game("Minecraft", "superviv", false, "Minecraft.Windows|javaw", "WASD", "", "123456789", "EQF", Space, Shift, Ctrl),
    };

    /// <summary>The keys of a game and their colours; none if it is not a known one.</summary>
    internal static IEnumerable<(int Vk, int Rgb)> KeysOf(string? program)
    {
        if (program is null || Games.FirstOrDefault(g => g.Programs.Contains(program, StringComparer.OrdinalIgnoreCase)) is not { } game) yield break;
        foreach (var (color, keys) in game.Groups) if (Lighting.Rgb.TryParse(color, out int rgb)) foreach (int k in keys) yield return (k, rgb);
    }

    /// <summary>A game answers to one profile only: the new one takes it from those that had it.</summary>
    internal static void Claim(Genre g, IEnumerable<Profile> others) { foreach (var p in others) p.Programs.RemoveAll(x => g.Programs.Contains(x.Trim(), StringComparer.OrdinalIgnoreCase)); }

    /// <summary>A profile like the person's usual one, tuned for the genre. Sensitivity is left alone:
    /// changing it behind someone's back ruins their aim.</summary>
    internal static Profile Make(Genre g, string name, Profile like, IEnumerable<string> taken, int[] rates, bool paint)
    {
        var used = new HashSet<string>(taken, StringComparer.OrdinalIgnoreCase); var l = like.Light;
        var p = new Profile { Name = name, Sound = g.Sound, Programs = (g.Programs.Length > 0 ? g.Programs : SoundPresets.ProgramsOf(g.Sound)).Where(x => !used.Contains(x)).ToList(), Light = new LightSettings { Effect = l.Effect, Speed = l.Speed, Colors = l.Colors, Color1 = l.Color1, Color2 = l.Color2, Paint = new(l.Paint) } };
        // Asleep, the mouse doesn't say its rates; all of them have this one.
        if (!g.Quick && (rates.Length == 0 || rates.Contains(1000))) p.Rate = 1000;
        if (paint && (g.Keys != "" || g.Groups.Length > 0))
        {
            p.Light.Effect = EffectKind.Pintado; p.Light.Paint = new();
            foreach (var k in Keyboard.KeyMap.Main.Concat(Keyboard.KeyMap.Pad)) p.Light.Paint[k.Id] = "#10182B";
            foreach (char c in g.Keys) if (c != ' ') p.Light.Paint[c] = g.Color;
            foreach (var (color, keys) in g.Groups) foreach (int k in keys) p.Light.Paint[k] = color;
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
