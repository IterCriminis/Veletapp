using System;
using System.Collections.Generic;
using System.Linq;
using Veletapp.Lighting;

namespace Veletapp.Keyboard;

/// <summary>One physical key. Sizes are in key units (1 = a letter key).</summary>
/// <param name="Id">Windows virtual key; the numpad's Enter is <see cref="KeyMap.NumEnter"/> and the
/// display keys and dial have ids of their own, since Windows has no code for them.</param>
/// <param name="Led">Position in the colour frame, -1 when the key has no light.</param>
/// <param name="Usage">Number in the keyboard's key report, 0 when it isn't there.</param>
/// <param name="Remap">Number the firmware uses to change what the key types, 0 when it can't.</param>
internal sealed record PhysicalKey(int Id, string Label, string Name, double X, double Y, double W, double H, int Led, int Usage, int Remap, bool Numpad);

/// <summary>The Everest Max. Keys are known by the number they have on a Spanish keyboard, wherever it is
/// from; what is printed on them comes from Windows (see <see cref="Legends"/>).</summary>
internal static class KeyMap
{
    public const int NumEnter = 0x10D, Display1 = 257, DialLeft = 262, DialRight = 263;
    /// <summary>The twelve keys with a screen of a Galleon 100 SD, and three ids for each of its dials: left, right and press.</summary>
    public const int Deck1 = 270, DeckDial = 285;

    public static IReadOnlyList<PhysicalKey> Main { get; private set; } = BuildMain(false, null);
    /// <summary>Goes up each time the keys change, for whoever keeps a copy.</summary>
    public static int Edition { get; private set; }

    /// <param name="ansi">The shape sold in the US: a lying Enter and no key next to the left Shift.</param>
    /// <param name="legends">What is printed on some keys, by id; the rest stay as they are.</param>
    public static void Shape(bool ansi, IReadOnlyDictionary<int, string>? legends)
    {
        var m = BuildMain(ansi, legends); _byUsage = m.Concat(Pad).Where(k => k.Usage > 0).ToDictionary(k => k.Usage); _byId = m.Concat(Pad).ToDictionary(k => k.Id); Main = m; Edition++;
    }
    public static readonly IReadOnlyList<PhysicalKey> Pad = BuildPad();

    public const double MainWidth = 18.5, PadWidth = 4, Gap = 0.4;
    public const double Width = MainWidth + Gap + PadWidth, Height = 6.5;

    /// <summary>Every lit key placed on the board, with the numpad on the chosen side.</summary>
    public static IReadOnlyList<PhysicalKey> Board(bool padOnRight)
    {
        double main = padOnRight ? 0 : PadWidth + Gap, pad = padOnRight ? MainWidth + Gap : 0;
        return Main.Select(k => k with { X = k.X + main }).Concat(Pad.Select(k => k with { X = k.X + pad })).ToList();
    }

    public static KeyFxBoard LightBoard(bool padOnRight)
    {
        var leds = new KeyFxLed[EverestUsb.LedCount];
        foreach (var k in Board(padOnRight).Where(k => k.Led >= 0))
            leds[k.Led] = new KeyFxLed(true, k.X + k.W / 2, k.Y + k.H / 2, k.Id == NumEnter ? 13 : k.Id, k.Numpad);
        return KeyFxBoard.FromCentres(leds);
    }

    private static volatile Dictionary<int, PhysicalKey> _byUsage =
        Main.Concat(Pad).Where(k => k.Usage > 0).ToDictionary(k => k.Usage);
    public static PhysicalKey? FromUsage(int usage) => _byUsage.GetValueOrDefault(usage);

    private static volatile Dictionary<int, PhysicalKey> _byId = Main.Concat(Pad).ToDictionary(k => k.Id);
    public static PhysicalKey? Find(int id) => _byId.GetValueOrDefault(id);

    public static string NameOf(int id) => id switch
    {
        >= Display1 and < Display1 + 4 => "Tecla con pantalla " + (id - Display1 + 1),
        >= Deck1 and < Deck1 + 12 => "Tecla con pantalla " + (id - Deck1 + 1),
        >= DeckDial and < DeckDial + 6 => (id < DeckDial + 3 ? "Dial izquierdo: " : "Dial derecho: ") + ((id - DeckDial) % 3 == 0 ? "girar a la izquierda" : (id - DeckDial) % 3 == 1 ? "girar a la derecha" : "pulsar"),
        DialLeft => "Dial: girar a la izquierda",
        DialRight => "Dial: girar a la derecha",
        _ => Find(id)?.Name ?? "Tecla " + id,
    };

    // ---- tables ----------------------------------------------------------------------------
    // Row by row as the keys sit on the board: id, label, LED, usage, remap number, width.

    private static List<PhysicalKey> BuildMain(bool ansi, IReadOnlyDictionary<int, string>? legends)
    {
        var o = new List<PhysicalKey>();
        double x = 0, y = 0;
        void K(int id, string label, int led, int usage, int remap, double w = 1, string? name = null, double h = 1)
        {
            if (legends is not null && legends.TryGetValue(id, out var printed)) { label = printed; name = null; }
            o.Add(new PhysicalKey(id, label, name ?? label, x, y, w, h, led, usage, remap, false)); x += w;
        }

        K(27, "Esc", 0, 0x29, 110); x = 2;
        for (int f = 0; f < 12; f++) { if (f is 4 or 8) x += 0.5; K(112 + f, "F" + (f + 1), 9 + 9 * f, 0x3A + f, 112 + f); }
        x = 15.25; K(44, "Impr", 117, 0x46, 124, name: "Imprimir pantalla"); K(145, "Despl", 114, 0x47, 125, name: "Bloq Despl"); K(19, "Pausa", 123, 0x48, 126);

        x = 0; y = 1.4;
        K(192, "º", 1, 0x35, 40);
        for (int n = 0; n < 10; n++) { int d = (n + 1) % 10; K(48 + d, d.ToString(), 10 + 9 * n, 0x1E + n, 2 + n); }
        K(189, "'", 100, 0x2D, 55); K(187, "¡", 109, 0x2E, 28); K(8, "⟵", 87, 0x2A, 15, 2, "Retroceso");
        x = 15.25; K(45, "Ins", 96, 0x49, 75, name: "Insertar"); K(36, "Inicio", 105, 0x4A, 80); K(33, "RePág", 115, 0x4B, 85);

        x = 0; y = 2.4;
        K(9, "Tab", 2, 0x2B, 16, 1.5, "Tabulador");
        Letters("QWERTYUIOP", 11, 9);
        K(219, "`", 101, 0x2F, 12); K(221, "+", 110, 0x30, 13);
        // The US one has that light where its backslash is, above Enter.
        if (ansi) K(220, "\\", 119, 0x31, 1, 1.5); else { x = 13.75; K(13, "Intro", 120, 0x28, 43, 1.25, h: 2); }
        x = 15.25; K(46, "Supr", 88, 0x4C, 76, name: "Suprimir"); K(35, "Fin", 97, 0x4D, 81); K(34, "AvPág", 106, 0x4E, 86);

        x = 0; y = 3.4;
        K(20, "Mayús", 3, 0x39, 30, 1.75, "Bloq Mayús");
        Letters("ASDFGHJKL", 12, 9);
        K(186, "Ñ", 93, 0x33, 27); K(222, "´", 102, 0x34, 41); if (ansi) K(13, "Intro", 120, 0x28, 43, 2.25); else K(220, "Ç", 111, 0x32, 1);

        x = 0; y = 4.4;
        K(160, "⇧", 4, 0xE1, 44, ansi ? 2.25 : 1.25, "Mayús izquierda"); if (!ansi) K(226, "<", 13, 0x64, 45);
        Letters("ZXCVBNM", 22, 9);
        K(188, ",", 85, 0x36, 53); K(190, ".", 94, 0x37, 54); K(191, "-", 103, 0x38, 42);
        K(161, "⇧", 121, 0xE5, 57, 2.75, "Mayús derecha");
        x = 16.25; K(38, "↑", 124, 0x52, 83, name: "Flecha arriba");

        x = 0; y = 5.4;
        K(162, "Ctrl", 5, 0xE0, 58, 1.25, "Ctrl izquierda"); K(91, "Win", 14, 0xE3, 59, 1.25, "Windows izquierda"); K(164, "Alt", 23, 0xE2, 60, 1.25);
        K(32, "", 41, 0x2C, 61, 6.25, "Espacio");
        K(165, "AltGr", 68, 0xE6, 62, 1.25); K(92, "Win", 77, 0xE7, 63, 1.25, "Windows derecha"); K(261, "Fn", 86, 0, 0, 1.25); K(163, "Ctrl", 95, 0xE4, 64, 1.25, "Ctrl derecha");
        x = 15.25; K(37, "←", 104, 0x50, 79, name: "Flecha izquierda"); K(40, "↓", 113, 0x51, 84, name: "Flecha abajo"); K(39, "→", 122, 0x4F, 89, name: "Flecha derecha");
        return o;

        void Letters(string row, int firstLed, int step)
        {
            for (int i = 0; i < row.Length; i++)
                K(row[i], row[i].ToString(), firstLed + step * i, 4 + row[i] - 'A', RemapOf(row[i]));
        }
    }

    /// <summary>The firmware numbers letters by their place on a US keyboard.</summary>
    private static int RemapOf(char c)
    {
        int i = "QWERTYUIOP".IndexOf(c); if (i >= 0) return 17 + i;
        i = "ASDFGHJKL".IndexOf(c); if (i >= 0) return 31 + i;
        return 46 + "ZXCVBNM".IndexOf(c);
    }

    private static List<PhysicalKey> BuildPad()
    {
        var o = new List<PhysicalKey>();
        void K(int id, string label, double x, double y, int led, int usage, int remap, double w = 1, double h = 1, string? name = null)
            => o.Add(new PhysicalKey(id, label, "Numérico " + (name ?? label), x, y, w, h, led, usage, remap, true));
        K(144, "Bloq", 0, 1.4, 6, 0x53, 90, name: "Bloq Num"); K(111, "/", 1, 1.4, 24, 0x54, 95); K(106, "*", 2, 1.4, 16, 0x55, 100); K(109, "-", 3, 1.4, 15, 0x56, 105);
        K(103, "7", 0, 2.4, 61, 0x5F, 91); K(104, "8", 1, 2.4, 69, 0x60, 96); K(105, "9", 2, 2.4, 70, 0x61, 101); K(107, "+", 3, 2.4, 7, 0x57, 106, h: 2);
        K(100, "4", 0, 3.4, 51, 0x5C, 92); K(101, "5", 1, 3.4, 52, 0x5D, 97); K(102, "6", 2, 3.4, 60, 0x5E, 102);
        K(97, "1", 0, 4.4, 34, 0x59, 93); K(98, "2", 1, 4.4, 42, 0x5A, 98); K(99, "3", 2, 4.4, 43, 0x5B, 103); K(NumEnter, "Intro", 3, 4.4, 33, 0x58, 108, h: 2);
        K(96, "0", 0, 5.4, 78, 0x62, 99, 2); K(110, ".", 2, 5.4, 79, 0x63, 104);
        return o;
    }
}
