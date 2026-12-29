using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Veletapp.Keyboard;

/// <summary>What is printed on the keys, asked to Windows: it knows every layout there is.</summary>
internal static class Legends
{
    /// <summary>Each key's id and its place on the board, as Windows numbers places.</summary>
    internal static readonly (int Id, int Place)[] Places =
        new[] { (192, 0x29), (189, 0x0C), (187, 0x0D), (219, 0x1A), (221, 0x1B), (186, 0x27), (222, 0x28), (220, 0x2B), (226, 0x56), (188, 0x33), (190, 0x34), (191, 0x35) }
        .Concat("1234567890".Select((c, i) => ((int)c, 2 + i))).Concat("QWERTYUIOP".Select((c, i) => ((int)c, 0x10 + i))).Concat("ASDFGHJKL".Select((c, i) => ((int)c, 0x1E + i))).Concat("ZXCVBNM".Select((c, i) => ((int)c, 0x2C + i))).ToArray();

    /// <summary>The layouts this person has in Windows; the first is the one in use.</summary>
    public static IReadOnlyList<(string Id, string Name)> Installed
    {
        get
        {
            var all = new nint[64]; int n = GetKeyboardLayoutList(all.Length, all); nint now = GetKeyboardLayout(0);
            return all.Take(n).Prepend(now).Distinct().Select(h => (Id(h), Name(h))).ToArray();
        }
    }
    private static string Id(nint h) => ((uint)h).ToString("X8");
    private static string Name(nint h) { try { string s = new CultureInfo((int)(h & 0xFFFF)).NativeName; return char.ToUpper(s[0]) + s[1..]; } catch (CultureNotFoundException) { return Id(h); } }

    /// <summary>Puts on the keys what this layout prints.</summary>
    /// <param name="layout">One of <see cref="Installed"/>; "" = the one in use.</param>
    /// <param name="shape">0 as usual in that country, 1 tall Enter, 2 lying Enter.</param>
    public static void Use(string layout, int shape)
    {
        try
        {
            var all = new nint[64]; int n = GetKeyboardLayoutList(all.Length, all); nint h = all.Take(n).FirstOrDefault(x => Id(x) == layout); if (h == 0) h = GetKeyboardLayout(0);
            KeyMap.Shape(shape == 2 || shape == 0 && Ansi((int)(h & 0xFFFF)), Read(h));
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { KeyMap.Shape(shape == 2, null); }
    }
    /// <summary>Countries where keyboards have the US shape.</summary>
    internal static bool Ansi(int language) => language is 0x0409 or 0x0404 or 0x0804 or 0x0412 or 0x041E or 0x0415 or 0x0413;

    private static Dictionary<int, string> Read(nint h)
    {
        var o = new Dictionary<int, string>(); var none = new byte[256];
        foreach (var (id, place) in Places)
        {
            uint vk = MapVirtualKeyExW((uint)place, 3, h); if (vk == 0) continue;
            // Without touching the state of accents half typed, which would spoil what is being written.
            var b = new StringBuilder(8); int n = ToUnicodeEx(vk, (uint)place, none, b, b.Capacity, 4, h); if (n == 0 || b.Length == 0) continue;
            string s = b.ToString(0, 1); if (!char.IsControl(s[0]) && s != " ") o[id] = s == "ß" ? s : s.ToUpperInvariant();
        }
        return o;
    }

    [DllImport("user32.dll")] private static extern nint GetKeyboardLayout(uint thread);
    [DllImport("user32.dll")] private static extern int GetKeyboardLayoutList(int n, [Out] nint[] l);
    [DllImport("user32.dll")] private static extern uint MapVirtualKeyExW(uint c, uint t, nint h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int ToUnicodeEx(uint vk, uint sc, byte[] state, [Out] StringBuilder b, int n, uint flags, nint h);
}
