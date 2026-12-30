using System;
using System.Collections.Generic;
using System.Linq;

namespace Veletapp.Keyboard;

/// <summary>What a keyboard has besides keys.</summary>
internal enum PartKind { /* a wheel lying in the edge */ Roller, Knob, /* a small button */ Button, Screen, /* a key that is a screen */ Tile }
internal sealed record Part(PartKind Kind, double X, double Y, double W, double H);

/// <summary>How each keyboard looks from above: how many keys it has and where, in key units. The sizes come
/// from the layouts in OpenLinkHub and G-Helper (GPL) and, for the rest, from how each model is sold.</summary>
internal sealed class BoardShape
{
    public IReadOnlyList<PhysicalKey> Keys { get; } public IReadOnlyList<Part> Parts { get; } public double Width { get; } public double Height { get; }
    private BoardShape(List<PhysicalKey> k, List<Part> p)
    {
        double top = Math.Min(k.Min(x => x.Y), p.Count == 0 ? 99 : p.Min(x => x.Y)); Keys = k.Select(x => x with { Y = x.Y - top }).ToList(); Parts = p.Select(x => x with { Y = x.Y - top }).ToList();
        Width = Math.Max(Keys.Max(x => x.X + x.W), p.Count == 0 ? 0 : Parts.Max(x => x.X + x.W)); Height = Math.Max(Keys.Max(x => x.Y + x.H), p.Count == 0 ? 0 : Parts.Max(x => x.Y + x.H));
    }

    /// <summary>The sizes a person can choose from when the guess is wrong.</summary>
    internal static readonly (string Id, string Name)[] Sizes = { ("completo", "Completo"), ("96", "Compacto con numérico (96 %)"), ("tkl", "Sin numérico (TKL)"), ("75", "Compacto (75 %)"), ("65", "Con flechas (65 %)"), ("60", "Mínimo (60 %)"), ("mano", "De una mano") };

    /// <summary>Part of the name and what it has: size first, then g + keys on the left, arriba + small keys
    /// over the numpad, media, rodillo, rueda, pantalla, and deck. The first that fits wins.</summary>
    private static readonly (string Name, string Spec)[] Known = """
        K100 Air|completo arriba4
        K100|completo g6 media rodillo rueda
        K95 Platinum|completo g6 media rodillo
        K95|completo g18 media rodillo
        K70 Core TKL|tkl sinimpr rueda
        K70 Pro TKL|tkl sinimpr rodillo
        K70 RGB TKL|tkl media rodillo
        K70 Pro Mini|60
        K70 Core|completo rueda
        K70|completo media rodillo
        K68|completo media
        K65 Plus|75 rueda
        K65 Pro Mini|65
        K65 RGB Mini|60
        K65|tkl
        K60|completo
        K55 Core TKL|tkl
        K55 Core|completo media
        K55|completo g6 media
        K57|completo g6 media
        Strafe RGB MK2|completo media rodillo
        Clipper|60
        Makr 75|75 rueda
        Vanguard 96|96 g6 pantalla rueda
        Vanguard 99|96 nav g6 pantalla
        Galleon|tkl deck
        BlackWidow V4 Pro|completo g5 media rodillo rueda
        BlackWidow V4 75|75 rodillo
        BlackWidow V4 Mini|65
        BlackWidow V4 Tenkeyless|tkl rodillo
        BlackWidow V4 Low-profile Tenkeyless|tkl rodillo
        BlackWidow V4|completo g6 media rodillo
        BlackWidow V3 Mini|65
        BlackWidow V3 TK|tkl
        BlackWidow V3|completo rodillo
        BlackWidow Elite|completo media rodillo
        BlackWidow Ultimate 2016|completo
        BlackWidow Tournament|tkl
        BlackWidow X Tournament|tkl
        BlackWidow X Ultimate|completo
        BlackWidow Ultimate|completo g5
        BlackWidow Stealth|completo g5
        BlackWidow (Classic)|completo g5
        BlackWidow Chroma|completo g5
        BlackWidow X Chroma|completo g5
        Huntsman Mini|60
        Huntsman V3 Pro Mini|60
        Huntsman V3 Pro TKL|tkl rodillo
        Huntsman V3 HE|tkl
        Huntsman V2 Tenkeyless|tkl
        Huntsman Tournament|tkl
        Huntsman Elite|completo media rodillo
        Huntsman V|completo media rodillo
        Ornata V3 Tenkeyless|tkl media
        Ornata V3|completo media
        Ornata V2|completo media rodillo
        DeathStalker V2 Pro TKL|tkl rodillo
        DeathStalker V2|completo rodillo
        Reclusa X Mini|65
        Joro|75
        Blade|75
        Book|75
        Tartarus|mano
        Orbweaver|mano
        Nostromo|mano
        G915 TKL|tkl media rodillo
        G915 X TKL|tkl media rodillo
        G913 TKL|tkl media rodillo
        G915|completo g5 media rodillo
        G913|completo g5 media rodillo
        G815|completo g5 media rodillo
        G910|completo g5 media rodillo
        G613|completo g6 media
        G710|completo g6 media rodillo
        G810|completo media rodillo
        G715|tkl media rodillo
        G713|tkl media rodillo
        G515|tkl
        G512|completo
        G513|completo
        G413 TKL|tkl
        G413 SE TKL|tkl
        G213|completo media
        PRO X 60|60
        PRO X TKL|tkl media rodillo
        PRO X|tkl
        G PRO|tkl
        PRO K|tkl
        PRO Gaming|tkl
        PRO Mechanical|tkl
        MX Keys Mini|75
        MX Mechanical Mini|75
        K380|75
        Falchion Ace 75|75
        Falchion|65
        Azoth|75 pantalla rueda
        Claymore|completo media rueda
        Strix Flare II Animate|completo media rodillo pantalla
        Strix Flare|completo media rodillo
        Strix Scope II 96|96
        Strix Scope NX TKL|tkl
        Strix Scope RX TKL|tkl
        Strix Scope TKL|tkl
        TUF Gaming K3 (Gen II)|96 rueda
        TUF Gaming K1|completo rueda
        TX 98|96 rueda
        Everest 60|60
        Apex Pro TKL|tkl rodillo pantalla
        Apex Pro Mini|60
        Apex|completo rodillo pantalla
        TKL|tkl
        Tenkeyless|tkl
        75%|75
        65%|65
        60%|60
        Mini|60
        """.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(l => l.Split('|')).Select(p => (p[0], p[1])).ToArray();

    public static string SpecOf(string name) => Known.FirstOrDefault(k => name.Contains(k.Name, StringComparison.OrdinalIgnoreCase)).Spec ?? "completo";

    private static readonly Dictionary<(string, int), BoardShape> Made = new();
    public static BoardShape Of(string spec) { lock (Made) return Made.TryGetValue((spec, KeyMap.Edition), out var s) ? s : Made[(spec, KeyMap.Edition)] = Build(spec); }

    private static BoardShape Build(string spec)
    {
        var w = spec.Split(' '); var keys = new List<PhysicalKey>(); var parts = new List<Part>(); string size = w[0]; bool Has(string s) => w.Contains(s);
        var all = KeyMap.Main; PhysicalKey K(int id) => all.First(k => k.Id == id); void Put(int id, double x, double y, double wide = 1) => keys.Add(K(id) with { X = x, Y = y, W = wide });
        PhysicalKey Plain(double x, double y, string label = "", double wide = 1, double high = 1) => new(-1, label, label, x, y, wide, high, -1, 0, 0, false);
        double right;                                                                                  // where the main part ends
        if (size == "mano")
        {
            for (int r = 0; r < 4; r++) for (int c = 0; c < 5; c++) keys.Add(Plain(c + (r == 0 ? 0 : 0.0), r, (r * 5 + c + 1).ToString()));
            parts.Add(new Part(PartKind.Knob, 5.25, 0.2, 1.1, 1.1)); parts.Add(new Part(PartKind.Knob, 5.35, 2.2, 1.3, 1.3)); parts.Add(new Part(PartKind.Button, 5.4, 3.7, 1.2, 0.3)); return new BoardShape(keys, parts);
        }
        if (size is "completo" or "tkl")
        {
            keys.AddRange(Has("sinimpr") ? all.Where(k => k.Id is not (44 or 145 or 19)) : all); right = KeyMap.MainWidth - 0.25;
        }
        else
        {
            // The letters stay as they are; around them everything moves closer.
            int[] moved = { 163, 165, 92, 261, 161, 37, 38, 39, 40, 45, 36, 33, 46, 35, 34, 44, 145, 19 };
            foreach (var k in all.Where(k => k.Y > 1 && !moved.Contains(k.Id))) keys.Add(k);
            bool small = size == "60";
            if (small) { Put(161, 12.25, 4.4, 2.75); Put(165, 10, 5.4, 1.25); Put(92, 11.25, 5.4, 1.25); Put(261, 12.5, 5.4, 1.25); Put(163, 13.75, 5.4, 1.25); right = 15; }
            else
            {
                Put(161, 12.25, 4.4, 1.75); Put(38, 14, 4.4); Put(165, 10, 5.4); Put(261, 11, 5.4); Put(163, 12, 5.4); Put(37, 13, 5.4); Put(40, 14, 5.4); Put(39, 15, 5.4); right = 16;
                bool nav = size != "96" || Has("nav"); if (nav) { Put(size == "75" || size == "96" ? 36 : 46, 15, 1.4); Put(size == "65" ? 36 : 33, 15, 2.4); Put(size == "65" ? 33 : 34, 15, 3.4); Put(size == "65" ? 34 : 35, 15, 4.4); }
            }
            // Without a row of its own, Esc takes the place of the key next to 1.
            if (size is "60" or "65") { keys.RemoveAll(k => k.Id == 192); Put(27, 0, 1.4); }
            else
            {
                Put(27, 0, 0.25); for (int f = 0; f < 12; f++) Put(112 + f, 1.25 + f + f / 4 * 0.25, 0.25); Put(46, 14, 0.25); if (size == "96") Put(44, 15, 0.25);
                if (size == "75" && !Has("rueda") && !Has("rodillo") && !Has("pantalla")) Put(44, 15, 0.25);
            }
        }
        if (size is "completo" or "96")
        {
            double x = size == "96" ? 16.25 : right + 0.25 + 0.15; if (size == "96" && !Has("nav")) x = 15.25;
            foreach (var k in KeyMap.Pad)
                // In the compact ones the last arrow takes half of the zero's place.
                keys.Add(size == "96" && !Has("nav") && k.Id == 96 ? k with { X = 16.25, W = 1 } : k with { X = k.X + x });
            if (size == "96" && !Has("nav")) { foreach (var (id, at) in new[] { (37, 13.25), (40, 14.25), (39, 15.25) }) { keys.RemoveAll(k => k.Id == id); Put(id, at, 5.4); } keys.RemoveAll(k => k.Id == 38 || k.Id == 161); Put(161, 12.25, 4.4, 1.85); Put(38, 14.15, 4.4); keys.RemoveAll(k => k.Id == 44); Put(44, 15.25, 0.25); }
            right = x + 4;
        }

        // What goes along the top: over the numpad if there is one, or in a strip of its own.
        double y = 0, from = right - 4; bool strip = size == "tkl" && !Has("sinimpr") || size is "60" or "65";
        if (strip) { y = -0.75; from = 14.5; } else if (size is "75" || Has("sinimpr")) { from = 15; if (Has("sinimpr")) from = 15.25; }
        if (Has("media")) for (int i = 0; i < 4; i++) parts.Add(new Part(PartKind.Button, strip ? from - 0.6 + i * 0.62 : from + 0.1 + i * 0.95, strip ? y + 0.08 : y + 0.52, strip ? 0.5 : 0.75, 0.32));
        if (Has("pantalla")) { double wide = size == "75" ? 1.5 : size == "tkl" ? 1.7 : 2.4, high = size == "96" ? 1.15 : strip ? 0.6 : 0.95; parts.Add(size == "75" ? new Part(PartKind.Screen, 15.05, -0.55, 0.95, 0.95) : Has("media") ? new Part(PartKind.Screen, from + 0.1, -0.95, 3.7, 1.25) : size == "96" && Has("rueda") ? new Part(PartKind.Screen, from + 1.1, 0.1, 1.7, 1.15) : new Part(PartKind.Screen, from + 0.1, y + (size == "96" ? 0.1 : 0), wide, high)); }
        if (Has("rodillo")) parts.Add(strip ? new Part(PartKind.Roller, 17, y + 0.05, 1.25, 0.4) : Has("pantalla") && Has("media") ? new Part(PartKind.Roller, right - 1.5, 0.92, 1.4, 0.3) : size == "75" || Has("sinimpr") ? new Part(PartKind.Roller, from + 0.05, 0.4, Has("sinimpr") ? 2.9 : 0.9, 0.6) : new Part(PartKind.Roller, right - 1.7, y, 1.6, 0.4));
        if (Has("rueda"))
            parts.Add(size == "75" ? new Part(PartKind.Knob, Has("pantalla") ? 13.95 : 15, Has("pantalla") ? -0.55 : 0.2, 0.95, 0.95) : size == "96" ? new Part(PartKind.Knob, right - 1.15, 0.15, 1.05, 1.05)
                : Has("sinimpr") ? new Part(PartKind.Knob, 17.2, 0, 1.05, 1.05) : Has("rodillo") ? new Part(PartKind.Knob, 0, -1.25, 1.1, 1.1) : new Part(PartKind.Knob, right - 1.2, 0, 1.1, 1.1));
        if (size == "75" && Has("pantalla")) { keys.RemoveAll(k => k.Id == 46); Put(46, 14, 0.4); }
        if (Has("deck"))
        {
            double x = right + 0.45; for (int d = 0; d < 2; d++) parts.Add(new Part(PartKind.Knob, x + 0.1 + d * 2.55, -1.15, 0.95, 0.95));
            parts.Add(new Part(PartKind.Screen, x, 0, 3.6, 1.9)); for (int r = 0; r < 4; r++) for (int c = 0; c < 3; c++) parts.Add(new Part(PartKind.Tile, x + c * 1.25, 2.1 + r * 1.1, 1.05, 1)); right = x + 3.6;
        }
        if (w.FirstOrDefault(s => s.StartsWith("arriba")) is { } up) for (int i = 0; i < up[6] - '0'; i++) keys.Add(Plain(right - 4 + i, 0, "G" + (i + 1)));
        if (w.FirstOrDefault(s => s.Length > 1 && s[0] == 'g' && char.IsDigit(s[1])) is { } left)
        {
            int n = int.Parse(left[1..]), columns = (n + 5) / 6; double shift = columns + 0.3; keys = keys.Select(k => k with { X = k.X + shift }).ToList(); parts = parts.Select(p => p with { X = p.X + shift }).ToList();
            double[] rows = n == 5 ? new[] { 1.4, 2.4, 3.4, 4.4, 5.4 } : new[] { size == "96" ? 0.25 : 0, 1.4, 2.4, 3.4, 4.4, 5.4 };
            for (int i = 0; i < n; i++) keys.Add(Plain(i % columns, rows[i / columns], "G" + (i + 1)));
        }
        return new BoardShape(keys, parts);
    }

    // ---- mice ----------------------------------------------------------------------------------

    /// <summary>The mice there are drawings of.</summary>
    internal static readonly (string Id, string Name)[] Mice = { ("raton", "Simétrico"), ("raton-mini", "Pequeño"), ("raton-ergo", "Para diestros"), ("raton-ambi", "Con botones a los dos lados"), ("raton-aletas", "Con muchos botones"), ("raton-pulgar", "Con reposapulgar"), ("raton-mmo", "Con botonera lateral"), ("raton-trabajo", "De oficina"), ("raton-vertical", "Vertical") };

    private static readonly (string Name, string Look)[] KnownMice = """
        Naga|raton-mmo
        Scimitar|raton-mmo
        Spatha|raton-mmo
        Aerox 9|raton-mmo
        G600|raton-mmo
        Darkstar|raton-mmo
        Vertical|raton-vertical
        Lift|raton-vertical
        MX Master|raton-trabajo
        MD301|raton-trabajo
        MX Ergo|raton-trabajo
        M720|raton-trabajo
        Pro Click Mini|raton-mini
        Pro Click|raton-trabajo
        G502|raton-aletas
        G402|raton-aletas
        M65|raton-aletas
        Nightsword|raton-aletas
        Basilisk Mobile|raton-mini
        Basilisk|raton-pulgar
        G604|raton-pulgar
        Chakram|raton-pulgar
        Dark Core|raton-pulgar
        Aerox 5|raton-pulgar
        Glaive|raton-pulgar
        G900|raton-ambi
        G903|raton-ambi
        Lancehead|raton-ambi
        Diamondback|raton-ambi
        Ouroboros|raton-ambi
        Taipan|raton-ambi
        Pugio|raton-ambi
        TUF Gaming M5|raton-ambi
        Viper Mini|raton-mini
        Viper Ultimate|raton-ambi
        Viper 8KHz|raton-ambi
        Sabre|raton-ergo
        DEX|raton-ergo
        DeathAdder|raton-ergo
        Mamba|raton-ergo
        Imperator|raton-ergo
        Gladius|raton-ergo
        Keris|raton-ergo
        TUF Gaming M3|raton-ergo
        Ironclaw|raton-ergo
        Harpoon|raton-ergo
        Nightsabre|raton-ergo
        Prime|raton-ergo
        G403|raton-ergo
        G703|raton-ergo
        G603|raton-ergo
        Katar|raton-mini
        Cobra|raton-mini
        Orochi|raton-mini
        Atheris|raton-mini
        Strix Carry|raton-mini
        MD200|raton-mini
        Mini|raton-mini
        G305|raton-mini
        G304|raton-mini
        MX Anywhere|raton-mini
        Pebble|raton-mini
        """.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(l => l.Split('|')).Select(p => (p[0], p[1])).ToArray();
    public static string MouseOf(string name) => KnownMice.FirstOrDefault(k => name.Contains(k.Name, StringComparison.OrdinalIgnoreCase)).Look ?? "raton";
}
