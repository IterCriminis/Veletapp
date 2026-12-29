using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Veletapp.Core;

namespace Veletapp.Sound;

/// <summary>What flattens each model of headphones, from the AutoEq project (MIT): thousands of them
/// measured by people who do that. The list and the few files needed are kept next to the settings.</summary>
internal sealed class Measured
{
    internal sealed record Model(string Name, string By, string Path);
    private const string Home = "https://raw.githubusercontent.com/jaakkopasanen/AutoEq/master/results/"; public const string None = "-";
    private readonly Config _c; private volatile Model[] _all = Array.Empty<Model>(); private readonly ConcurrentDictionary<string, List<SoundPresets.Filter>> _files = new(); private readonly HashSet<string> _failed = new(); private int _busy;
    private static string Folder => Path.Combine(Paths.Data, "auriculares");
    /// <summary>There are new corrections to apply.</summary>
    public event Action? Ready;
    public int Count => _all.Length;

    public Measured(Config c) => _c = c;

    // ---- telling models apart ------------------------------------------------------------------

    private static readonly HashSet<string> Noise = new("wireless gaming headset headphones headphone headphones earphones earphone auriculares auricular audífono audifono con micrófono microfono de los the usb rgb stereo estéreo handsfree hands free ag audio bluetooth lightspeed g device le_ true tws inalámbricos inalambricos r".Split(' ')) ;
    private static readonly HashSet<string> Brands = new("corsair logitech razer steelseries hyperx sony apple samsung bose sennheiser jbl xiaomi mi beats anker soundcore jabra nothing marshall akg beyerdynamic google huawei oneplus philips skullcandy asus rog astro turtle beach edifier audeze shure focal hifiman panasonic technics pioneer microsoft creative epos lg honor oppo realme denon bang olufsen".Split(' '));

    /// <summary>A name down to what makes it that model: "Headphones (WH-1000XM5 Stereo)" is "wh1000xm5".</summary>
    internal static string Core(string name)
    {
        int open = name.IndexOf(" ("), end = name.LastIndexOf(')');
        if (open > 0 && end > open && name[..open].Split(' ').All(w => Noise.Contains(w.ToLowerInvariant()))) name = name[(open + 2)..end];
        name = Regex.Replace(name, @"^.{2,40}?['’]s\s+", ""); name = Regex.Replace(name, @"\s+de\s+\p{Lu}.*$", "");
        name = Regex.Replace(name, @"\((?![^)]*gen)[^)]*\)", " "); name = Regex.Replace(name, @"\([RrCc]\)|[®™]", "");
        var words = Regex.Split(name.ToLowerInvariant(), @"[^\p{L}\p{N}+]+").Where(w => w.Length > 0 && !Noise.Contains(w)).ToList(); var model = words.Where(w => !Brands.Contains(w)).ToList();
        string s = string.Concat(model.Count > 0 ? model : words); return s == "virtuoso" ? "virtuosose" : s;       // the same drivers
    }

    private static readonly string[] Trusted = { "oratory1990", "crinacle", "Rtings", "Innerfidelity", "Super Review", "Kuulokenurkka", "HypetheSonics" };
    private static int Rank(Model m) { int i = Array.IndexOf(Trusted, m.By); return (i < 0 ? 9 : i) + (m.Path.Contains("EARS") ? 20 : 0) + (m.Name.Contains('(') && !m.Name.Contains("gen", StringComparison.OrdinalIgnoreCase) ? 40 : 0) + (m.Name.Contains("ANC o", StringComparison.OrdinalIgnoreCase) && !m.Name.Contains("ANC off", StringComparison.OrdinalIgnoreCase) ? -5 : 0); }

    internal static Model[] Read(string index)
    {
        var l = new List<Model>();
        foreach (string x in index.Split('\n'))
        {
            if (!x.StartsWith("- [")) continue; int a = x.IndexOf("](./"), b = x.LastIndexOf(") by "); if (a < 0 || b < a) continue;
            string by = x[(b + 5)..].Trim(); int on = by.IndexOf(" on "); if (on > 0) by = by[..on]; l.Add(new Model(x[3..a], by, x[(a + 4)..b]));
        }
        return l.ToArray();
    }

    /// <summary>The model a device surely is, or null when its name fits none or could be several.</summary>
    internal static Model? Guess(IEnumerable<Model> all, string device)
    {
        string core = Core(device); if (core.Length < 3) return null;
        // AirPods don't say of which generation they are.
        if (core is "airpods" or "airpodspro") return null;
        return all.Where(m => Core(m.Name) == core).OrderBy(Rank).FirstOrDefault();
    }

    internal static List<Model> Search(IEnumerable<Model> all, string text, int most = 8)
    {
        var words = Regex.Split(text.ToLowerInvariant(), @"[^\p{L}\p{N}+]+").Where(w => w.Length > 0).ToArray(); if (words.Length == 0) return new();
        return all.Where(m => { string n = m.Name.ToLowerInvariant(); return words.All(n.Contains); }).GroupBy(m => m.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.OrderBy(Rank).First()).OrderBy(m => m.Name.Contains('(') ? 1 : 0).ThenBy(m => m.Name.Length).ThenBy(m => m.Name).Take(most).ToList();
    }
    public List<Model> Find(string text) => Search(_all, text);
    /// <summary>What to look for to begin with.</summary>
    public static string Hint(string device) { string c = Core(device); return c.StartsWith("airpods") ? "AirPods" + (c.Contains("pro") ? " Pro" : "") : ""; }

    // ---- filters -------------------------------------------------------------------------------

    internal static List<SoundPresets.Filter> Parse(string file)
    {
        var l = new List<SoundPresets.Filter>();
        foreach (Match m in Regex.Matches(file, @"ON (PK|LSC|HSC|LS|HS) Fc ([\d.]+) Hz Gain (-?[\d.]+) dB Q ([\d.]+)"))
        {
            double N(int g) => double.Parse(m.Groups[g].Value, CultureInfo.InvariantCulture); double hz = N(2), gain = N(3), q = N(4);
            if (hz is >= 10 and <= 22000 && Math.Abs(gain) <= 20 && q is >= 0.1 and <= 20) l.Add(new(m.Groups[1].Value[0], hz, gain, q));
        }
        return l;
    }

    /// <summary>The model chosen by hand for an output, or the one its name says.</summary>
    public Model? Of(string output)
    {
        if (_c.Sound.Models.TryGetValue(output, out string? path)) return path == None ? null : _all.FirstOrDefault(m => m.Path == path) ?? new Model(Uri.UnescapeDataString(path.Split('/')[^1]), Uri.UnescapeDataString(path.Split('/')[0]), path);
        return _guessed.GetOrAdd(output, o => Guess(_all, o) is { } m ? new[] { m } : Array.Empty<Model>()).FirstOrDefault();
    }
    private readonly ConcurrentDictionary<string, Model[]> _guessed = new();
    public bool Refused(string output) => _c.Sound.Models.GetValueOrDefault(output) == None;

    /// <summary>What corrects an output, or null when nothing is known (yet).</summary>
    public List<SoundPresets.Filter>? For(string output)
    {
        if (Refused(output)) return null;
        if (Of(output) is { } m && _files.TryGetValue(m.Path, out var f)) return f;
        return Core(output) == "virtuosose" && !_c.Sound.Models.ContainsKey(output) ? SoundPresets.VirtuosoFilters : null;
    }

    public void Choose(string output, Model? m) { _c.Sound.Models = new(_c.Sound.Models) { [output] = m?.Path ?? None }; lock (_failed) _failed.Clear(); }

    /// <summary>Gets what is missing for these outputs. Safe to call often.</summary>
    public void Look(IReadOnlyList<string> outputs)
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        Task.Run(async () =>
        {
            bool news = false;
            try
            {
                Directory.CreateDirectory(Folder); string list = Path.Combine(Folder, "indice.txt"); var here = new FileInfo(list);
                if (_all.Length == 0 && here.Exists) { _all = Read(await File.ReadAllTextAsync(list)); _guessed.Clear(); news = true; }
                if (outputs.Count > 0 && _c.Online && (!here.Exists || here.LastWriteTime < DateTime.Now.AddDays(-14)) && Try("indice"))
                {
                    string text = await Net.Text(Home + "INDEX.md"); var got = Read(text);
                    if (got.Length > 1000) { await File.WriteAllTextAsync(list, text); _all = got; _guessed.Clear(); news = true; Log.Write($"[Sonido] {got.Length} mediciones de auriculares"); }
                }
                foreach (string o in outputs)
                {
                    if (Of(o) is not { } m || _files.ContainsKey(m.Path)) continue;
                    string kept = Path.Combine(Folder, string.Concat(Uri.UnescapeDataString(m.Path).Select(ch => char.IsLetterOrDigit(ch) || ch is ' ' or '-' or '.' ? ch : '_')) + ".txt"), text;
                    if (File.Exists(kept)) text = await File.ReadAllTextAsync(kept);
                    else { if (!_c.Online || !Try(m.Path)) continue; string path = m.Path.Replace("#", "%23"); text = await Net.Text(Home + path + "/" + path.Split('/')[^1] + "%20ParametricEQ.txt", 100_000); if (Parse(text).Count > 0) await File.WriteAllTextAsync(kept, text); }
                    if (Parse(text) is { Count: > 0 } f) { _files[m.Path] = f; news = true; Log.Write($"[Sonido] corrección: {m.Name}, medido por {m.By}"); }
                }
            }
            catch (Exception ex) { Log.Write("[Sonido] mediciones: " + ex.Message); }
            finally { Volatile.Write(ref _busy, 0); }
            if (news) Ready?.Invoke();
        });
        bool Try(string what) { lock (_failed) return _failed.Add(what); }         // once each time the program is opened
    }
}
