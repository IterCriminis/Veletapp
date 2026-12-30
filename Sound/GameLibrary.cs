using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Veletapp.Sound;

/// <summary>Tells the kind of a game by the folder its shop installed it in, which carries its title even
/// when the program is called "Game.exe".</summary>
internal static class GameLibrary
{
    private static readonly ConcurrentDictionary<string, string?> Found = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Lazy<(Dictionary<string, string> Exact, List<(string Start, string Kind)> Starts)> Titles = new(Load);

    /// <summary>The kind of a program already seen running.</summary>
    public static string? KindOf(string? program) => program is not null && Found.TryGetValue(program, out var k) ? k : null;
    public static void Saw(string program, string? path) { var t = TitleIn(path); Found[program] = t is null ? null : Kind(t); if (t is null) Bought.TryRemove(program, out _); else Bought[program] = true; }
    private static readonly ConcurrentDictionary<string, bool> Bought = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>For games that aren't on the list: one from a shop's folder filling the screen, or anything with the screen for itself.</summary>
    public static bool LooksPlayed(string program, bool fullScreen, bool ownsScreen) => ownsScreen || (fullScreen && Bought.ContainsKey(program));

    private static readonly HashSet<string> Shops = new(StringComparer.OrdinalIgnoreCase) { "XboxGames", "Epic Games", "EpicGames", "GOG Games", "Riot Games", "EA Games", "Origin Games", "Amazon Games", "Ubisoft Games", "Games", "Juegos" };
    /// <summary>The folder right under a shop's own: the game's title.</summary>
    internal static string? TitleIn(string? path)
    {
        var p = (path ?? "").Split('\\', '/');
        for (int i = 0; i < p.Length - 2; i++)
            if ((p[i].Equals("steamapps", StringComparison.OrdinalIgnoreCase) && p[i + 1].Equals("common", StringComparison.OrdinalIgnoreCase)) || (Shops.Contains(p[i]) && !Shops.Contains(p[i + 1])))
            {
                int at = p[i].Equals("steamapps", StringComparison.OrdinalIgnoreCase) ? i + 2 : i + 1; return at < p.Length - 1 ? p[at] : null;
            }
        return null;
    }

    internal static string? Kind(string title)
    {
        string t = Plain(title); if (t == "") return null; var (exact, starts) = Titles.Value;
        if (exact.TryGetValue(t, out var k)) return k;
        // The longest wins: "Dark Souls" before "Dark".
        return starts.Where(s => t.StartsWith(s.Start, StringComparison.Ordinal)).OrderByDescending(s => s.Start.Length).Select(s => s.Kind).FirstOrDefault();
    }

    /// <summary>Only letters and digits, so "The Witcher® 3: Wild Hunt" and "TheWitcher3" can meet.</summary>
    internal static string Plain(string s)
    {
        s = s.Replace("&", "and").ToLowerInvariant(); if (s.StartsWith("the ")) s = s[4..];
        s = string.Concat(s.Where(c => c is >= 'a' and <= 'z' or >= '0' and <= '9'));
        for (bool again = true; again;) { again = false; foreach (string tail in Tails) if (s.Length > tail.Length + 2 && s.EndsWith(tail)) { s = s[..^tail.Length]; again = true; } }
        return s;
    }
    private static readonly string[] Tails = { "edition", "gameoftheyear", "goty", "definitive", "complete", "enhanced", "remastered", "ultimate", "deluxe", "anniversary", "directorscut", "demo", "beta" };

    private static (Dictionary<string, string>, List<(string, string)>) Load()
    {
        var exact = new Dictionary<string, string>(); var starts = new List<(string, string)>();
        using var r = new StreamReader(typeof(GameLibrary).Assembly.GetManifestResourceStream("juegos")!);
        while (r.ReadLine() is { } line)
        {
            int c = line.IndexOf(':'); if (line.StartsWith('#') || c < 0) continue; string kind = line[..c].Trim();
            foreach (string raw in line[(c + 1)..].Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                if (raw.EndsWith('*')) starts.Add((Plain(raw[..^1]), kind)); else exact.TryAdd(Plain(raw), kind);
        }
        return (exact, starts);
    }
}
