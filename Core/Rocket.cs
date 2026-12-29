using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Veletapp.Core;

/// <summary>Rocket League's own Stats API: messages one after another over a line on this very PC.</summary>
internal static class Rocket
{
    public const int Blue = 0x1E6BFF, Orange = 0xFF6A00, Port = 49123;

    /// <summary>Takes the complete messages out of what has arrived; they come with nothing in between.</summary>
    internal static List<string> Split(StringBuilder heap)
    {
        var all = new List<string>(); string s = heap.ToString(); int depth = 0, start = 0, used = 0; bool quoted = false;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (quoted) { if (c == '\\') i++; else if (c == '"') quoted = false; continue; }
            if (c == '"' && depth > 0) quoted = true;
            else if (c == '{') { if (depth++ == 0) start = i; }
            else if (c == '}' && depth > 0 && --depth == 0) { all.Add(s[start..(i + 1)]); used = i + 1; }
        }
        heap.Remove(0, used); return all;
    }

    /// <summary>Whether the message changes anything. No state = the match is over.</summary>
    /// <param name="me">The player on this PC, "Steam|number|"; empty = not known.</param>
    internal static bool Read(string message, string me, out GameState? g)
    {
        g = null; using var d = JsonDocument.Parse(message); string what = GameFeed.Str(d.RootElement, "Event");
        if (what == "MatchDestroyed") return true;
        if (what != "UpdateState" || GameFeed.At(d.RootElement, "Data") is not { } data) return false;
        // The game sends the contents as text inside the text; its documentation shows them as they are.
        using var inner = data.ValueKind == JsonValueKind.String ? JsonDocument.Parse(data.GetString()!) : null; var o = inner?.RootElement ?? data;
        int blue = 0, orange = 0, one = Blue, two = Orange;
        if (GameFeed.At(o, "Game", "Teams") is { ValueKind: JsonValueKind.Array } teams)
            foreach (var t in teams.EnumerateArray())
                if (GameFeed.Num(t, -1, "TeamNum") == 0) { blue = (int)GameFeed.Num(t, 0, "Score"); one = Color(GameFeed.Str(t, "ColorPrimary"), Blue); }
                else if (GameFeed.Num(t, -1, "TeamNum") == 1) { orange = (int)GameFeed.Num(t, 0, "Score"); two = Color(GameFeed.Str(t, "ColorPrimary"), Orange); }
        var car = Mine(o, me);
        g = new GameState(-1, Dead: car is { } x && GameFeed.At(x, "bDemolished") is { ValueKind: JsonValueKind.True })
        {
            Score = (blue, orange), BlueColor = one, OrangeColor = two, Boost = car is { } y ? Math.Min(1, GameFeed.Num(y, -100, "Boost") / 100) : -1,
            Left = GameFeed.Num(o, -1, "Game", "TimeSeconds"), Overtime = GameFeed.At(o, "Game", "bOvertime") is { ValueKind: JsonValueKind.True }
        };
        return true;
    }

    /// <summary>This player's car: by its Steam number, the one the camera follows, or the only one that tells its boost.</summary>
    private static JsonElement? Mine(JsonElement o, string me)
    {
        if (GameFeed.At(o, "Players") is not { ValueKind: JsonValueKind.Array } list) return null; var cars = list.EnumerateArray().ToArray();
        if (me != "") foreach (var c in cars) if (GameFeed.Str(c, "PrimaryId").StartsWith(me, StringComparison.OrdinalIgnoreCase)) return c;
        if (GameFeed.At(o, "Game", "bHasTarget") is { ValueKind: JsonValueKind.True }) foreach (var c in cars) if (GameFeed.Str(c, "Name") is { Length: > 0 } n && n == GameFeed.Str(o, "Game", "Target", "Name")) return c;
        var tell = cars.Where(c => GameFeed.Num(c, -1, "Boost") >= 0).ToArray(); return tell.Length == 1 ? tell[0] : null;
    }

    private static int Color(string hex, int otherwise) => int.TryParse(hex.TrimStart('#'), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int c) && Math.Max(c >> 16 & 255, Math.Max(c >> 8 & 255, c & 255)) >= 0x60 ? c & 0xFFFFFF : otherwise;

    internal static string SteamPlayer()
    {
        try { using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam\ActiveProcess"); return k?.GetValue("ActiveUser") is int n && n != 0 ? $"Steam|{76561197960265728L + (uint)n}|" : ""; }
        catch { return ""; }        // no Steam: the camera or the boost will tell
    }

    // ---- turning it on -------------------------------------------------------------------------

    /// <summary>The settings files the game may read, the player's own first.</summary>
    internal static List<string> Settings(IEnumerable<string> steam)
    {
        var files = new List<string>(); string sub = Path.Combine("TAGame", "Config");
        string own = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "My Games", "Rocket League", sub); if (Directory.Exists(own)) files.Add(Path.Combine(own, "TAStatsAPI.ini"));
        foreach (string home in steam.Select(x => Path.Combine(x, "steamapps", "common", "rocketleague")).Concat(Epic()).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string at = Path.Combine(home, sub); if (!Directory.Exists(at)) continue;
            files.Add(File.Exists(Path.Combine(at, "TAStatsAPI.ini")) ? Path.Combine(at, "TAStatsAPI.ini") : Path.Combine(at, "DefaultStatsAPI.ini"));
        }
        return files;
    }

    private static IEnumerable<string> Epic()
    {
        string at = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic", "EpicGamesLauncher", "Data", "Manifests"); if (!Directory.Exists(at)) yield break;
        foreach (string f in Directory.GetFiles(at, "*.item"))
        {
            string where = ""; try { using var d = JsonDocument.Parse(File.ReadAllText(f)); if (GameFeed.Str(d.RootElement, "AppName") == "Sugar") where = GameFeed.Str(d.RootElement, "InstallLocation"); } catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { }
            if (where != "") yield return where;
        }
    }

    /// <summary>Changes only what keeps it off; a rate or a port somebody already chose stays.</summary>
    internal static (string Text, int Port) TurnOn(string ini)
    {
        const string title = "[TAGame.MatchStatsExporter_TA]"; string end = ini.Contains("\r\n") || ini == "" ? "\r\n" : "\n"; var lines = ini.Split('\n').Select(x => x.TrimEnd('\r')).ToList();
        int at = lines.FindIndex(x => x.Trim().Equals(title, StringComparison.OrdinalIgnoreCase));
        if (at < 0) { while (lines.Count > 0 && lines[^1].Trim() == "") lines.RemoveAt(lines.Count - 1); if (lines.Count > 0) lines.Add(""); at = lines.Count; lines.Add(title); lines.Add(""); }
        double Set(string key, double otherwise, double most)
        {
            for (int i = at + 1; i < lines.Count && !lines[i].TrimStart().StartsWith('['); i++)
                if (Regex.Match(lines[i], $@"^\s*{key}\s*=\s*([^;\s]*)", RegexOptions.IgnoreCase) is { Success: true } m)
                {
                    if (double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v > 0 && v <= most) return v;
                    lines[i] = $"{key}={otherwise}"; return otherwise;
                }
            lines.Insert(at + 1, $"{key}={otherwise}"); return otherwise;
        }
        int port = (int)Set("Port", Port, 65535); Set("PacketSendRate", 20, 120); return (string.Join(end, lines), port);
    }
}
