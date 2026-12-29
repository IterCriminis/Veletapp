using System;
using Veletapp.Core;
using Veletapp.Keyboard;

namespace Veletapp.Lighting;

/// <summary>What is drawn over any effect: figures on the F row, and how the game is going.</summary>
internal static class Overlay
{
    /// <summary>The F row by thirds, four keys each: how full (0 to 1) and in which colour; null = nothing there.</summary>
    public static void Bar(int[] f, (double Full, int Color)?[] thirds)
    {
        for (int t = 0; t < 3 && t < thirds.Length; t++) if (thirds[t] is { } g) Gauge(f, k => 112 + t * 4 + k, 4, g.Full, g.Color);
    }

    private static void Gauge(int[] f, Func<int, int> key, int n, double full, int color)
    {
        for (int k = 0; k < n; k++) if (KeyMap.Find(key(k)) is { Led: >= 0 } x) f[x.Led] = Rgb.Lerp(Rgb.Scale(color, 0.10), color, Math.Clamp(full * n - k, 0, 1));
    }

    /// <summary>Life, fuel or the score on F1 to F12; bullets, mana, boost or throttle on the numbers; the bomb
    /// or the clock on the numpad, and the whole board for a flash, a fire, a goal or too many Gs.</summary>
    public static void Game(int[] f, GameState g, double t, double bombFor, double goalFor = 99, int goal = 0)
    {
        if (g.Dead) for (int i = 0; i < f.Length; i++) f[i] = Rgb.Scale(f[i], 0.12);
        double beat = 0.5 + 0.5 * Math.Sin(t * 9);
        if (g.Health >= 0) Life(f, g, beat); else if (g.Score is { } s) Goals(f, s, g); else if (g.Fuel >= 0) Gauge(f, k => 112 + k, 12, g.Fuel, g.Fuel <= 0.15 ? Rgb.Scale(0xFF0000, 0.35 + 0.65 * beat) : 0xFFB000);
        if (!g.Dead && g.Boost >= 0) Numbers(f, g.Boost, 0xFF9A20);
        if (g.Throttle >= 0) Numbers(f, g.Throttle, g.Throttle > 1.005 ? 0xFF3A10 : 0x30D0FF);
        if (g.Overtime || g.Left is > 0 and <= 30)
        {
            int clock = Rgb.Scale(g.Overtime ? 0xFFC020 : 0xFF1500, g.Overtime ? 0.4 + 0.6 * (0.5 + 0.5 * Math.Sin(t * 3)) : 0.15 + 0.85 * beat);
            foreach (var k in KeyMap.Pad) if (k.Led >= 0) f[k.Led] = clock;
        }
        if (g.G > 6) for (int i = 0; i < f.Length; i++) f[i] = Rgb.Lerp(f[i], 0x900000, Math.Min(0.85, (g.G - 6) / 5));
        Trouble(f, g, beat, bombFor);
        if (goalFor < 3) for (int i = 0; i < f.Length; i++) f[i] = Rgb.Lerp(f[i], goal, (1 - goalFor / 3) * (0.6 + 0.4 * beat));
    }

    private static void Numbers(int[] f, double full, int color) => Gauge(f, k => k == 9 ? 48 : 49 + k, 10, full, color);

    /// <summary>A key for each goal: the blues from F1 on, the oranges from F7 on.</summary>
    private static void Goals(int[] f, (int Blue, int Orange) s, GameState g)
    {
        Gauge(f, k => 112 + k, 6, s.Blue / 6.0, g.BlueColor); Gauge(f, k => 118 + k, 6, s.Orange / 6.0, g.OrangeColor);
    }

    private static void Life(int[] f, GameState g, double beat)
    {
        int life = PcMonitorFx.Heat(1 - g.Health, 0.2, 0.8); if (g.Health is > 0 and <= 0.25) life = Rgb.Scale(0xFF0000, 0.35 + 0.65 * beat);
        Gauge(f, k => 112 + k, 12, g.Health, life);
        if (!g.Dead && (g.Ammo >= 0 || g.Mana >= 0)) Numbers(f, g.Ammo >= 0 ? g.Ammo : g.Mana, g.Ammo < 0 ? 0x2F6FFF : g.Ammo <= 0.25 ? 0xFF4020 : 0xFFC860);
    }

    private static void Trouble(int[] f, GameState g, double beat, double bombFor)
    {
        if (g.Bomb)
        {
            // Faster and faster, like its beeps: it goes off after forty seconds.
            double left = Math.Clamp(1 - bombFor / 40, 0, 1); int red = Rgb.Scale(0xFF1500, 0.15 + 0.85 * (Math.Sin(bombFor * (18 - 14 * left)) > 0 ? 1 : 0));
            foreach (var k in KeyMap.Pad) if (k.Led >= 0) f[k.Led] = red;
        }
        if (g.Burn > 0) for (int i = 0; i < f.Length; i++) f[i] = Rgb.Lerp(f[i], 0xFF5A00, Math.Min(1, g.Burn) * (0.35 + 0.3 * beat));
        if (g.Flash > 0) for (int i = 0; i < f.Length; i++) f[i] = Rgb.Lerp(f[i], 0xFFFFFF, Math.Min(1, g.Flash));
    }

    /// <summary>What a third of the F row may show.</summary>
    public static readonly (string Id, string Name)[] Figures =
        { ("", "Nada"), ("cpu", "Procesador"), ("gpu", "Gráfica"), ("temp", "Temperatura de la gráfica"), ("ram", "Memoria"), ("volumen", "Volumen"), ("raton", "Batería del ratón"), ("auriculares", "Batería de los auriculares") };
}
