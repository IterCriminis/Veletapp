using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Veletapp.Core;

/// <summary>The program is written in Spanish; other languages are text files (see Idiomas/en.txt)
/// that go inside the program or in the "idiomas" folder next to the settings.</summary>
internal static class L
{
    private static Dictionary<string, string> _words = new(); private static (Regex Shape, string Said)[] _shapes = Array.Empty<(Regex, string)>(); private static readonly ConcurrentDictionary<string, string> _known = new();
    /// <summary>Two letters; "es" is the program's own language.</summary>
    public static string Now { get; private set; } = "es";

    /// <summary>The one asked for or, with "", Windows' own. Whoever reads none of them gets English,
    /// except where Spanish is also spoken.</summary>
    public static void Use(string wanted)
    {
        string id = wanted != "" ? wanted : CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        if (id is "ca" or "gl" or "eu" && Read(id) is null) id = "es";
        string? text = id == "es" ? "" : Read(id); if (text is null) { id = "en"; text = Read(id) ?? ""; }
        var w = Parse(text); Now = id; _words = w; _known.Clear();
        _shapes = w.Where(p => p.Key.Contains("{0}")).OrderByDescending(p => p.Key.Length).Select(p => (new Regex("^" + Regex.Replace(Regex.Escape(p.Key), @"\\\{(\d)}", m => $"(?<a{m.Groups[1].Value}>.+?)") + "$", RegexOptions.Singleline | RegexOptions.CultureInvariant), p.Value)).ToArray();
    }

    /// <summary>A text in the person's language, or as it is when nobody has translated it.</summary>
    public static string T(string s)
    {
        if (_words.Count == 0 || s.Length < 2) return s;
        if (_words.TryGetValue(s, out var t)) return t;
        if (_known.TryGetValue(s, out t)) return t;
        t = s;
        foreach (var (shape, said) in _shapes)
            if (shape.Match(s) is { Success: true } m) { t = Regex.Replace(said, @"\{(\d)}", x => T(m.Groups["a" + x.Groups[1].Value].Value)); break; }
        if (_known.Count > 2000) _known.Clear();          // figures that change all the time
        return _known[s] = t;
    }

    /// <summary>What is printed on a key, which is shorter than its name.</summary>
    public static string Cap(string s) => _words.TryGetValue("tecla:" + s, out var t) ? t : s;

    /// <summary>Every language there is, by its own name.</summary>
    public static (string Id, string Name)[] All
    {
        get
        {
            var ids = typeof(L).Assembly.GetManifestResourceNames().Where(n => n.StartsWith("idiomas/")).Select(n => n[8..^4]).ToList();
            if (Directory.Exists(Folder)) ids.AddRange(Directory.GetFiles(Folder, "*.txt").Select(f => Path.GetFileNameWithoutExtension(f).ToLowerInvariant()));
            return ids.Distinct().Select(i => (i, Parse(Read(i) ?? "").GetValueOrDefault("idioma", i))).Prepend(("es", "Español")).ToArray();
        }
    }

    private static string Folder => Path.Combine(Paths.Data, "idiomas");
    private static string? Read(string id)
    {
        if (!Regex.IsMatch(id, "^[a-z]{2,3}(-[a-z]{2,4})?$")) return null;
        try { string own = Path.Combine(Folder, id + ".txt"); if (File.Exists(own)) return File.ReadAllText(own); } catch (IOException) { }
        using var s = typeof(L).Assembly.GetManifestResourceStream($"idiomas/{id}.txt"); return s is null ? null : new StreamReader(s).ReadToEnd();
    }

    internal static Dictionary<string, string> Parse(string text)
    {
        var d = new Dictionary<string, string>(); string? key = null;
        foreach (string raw in text.Split('\n'))
        {
            string l = raw.TrimEnd('\r'); if (l.Length == 0 || l[0] == '#') continue;
            if (!l.StartsWith("  ")) key = l.Replace("\\n", "\n"); else if (key is not null) { d[key] = l[2..].Replace("\\n", "\n"); key = null; }
        }
        return d;
    }
}
