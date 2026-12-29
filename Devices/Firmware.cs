using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Veletapp.Core;

namespace Veletapp.Devices;

/// <summary>What is known about a device's own program.</summary>
internal sealed class FirmwareRecord
{
    public string Name { get; set; } = ""; public string Version { get; set; } = "";
    /// <summary>The newest its maker has published; "" = it doesn't say.</summary>
    public string Latest { get; set; } = ""; public DateTime Checked { get; set; } public string Told { get; set; } = ""; public string Url { get; set; } = "";
    [System.Text.Json.Serialization.JsonIgnore] public bool Old => Latest != "" && Firmware.Compare(Latest, Version) > 0;
}

/// <summary>Asks the makers' own pages, once a day, whether there is something newer for what is
/// connected. It never installs it: that is done with the maker's tool, because a mistake there
/// leaves a device useless.</summary>
internal sealed class Firmware : IDisposable
{
    private readonly Config _c; private readonly Timer _timer; private readonly object _gate = new(); private int _busy; private readonly HashSet<string> _here = new();
    public event Action? Changed; public event Action<FirmwareRecord>? Found;
    private readonly Dictionary<string, (string Maker, DeviceKind Kind)> _kinds = new();

    public Firmware(Config c) { _c = c; _timer = new Timer(_ => Check(false), null, Timeout.Infinite, Timeout.Infinite); }
    public void Dispose() => _timer.Dispose();

    /// <summary>A device has just appeared with this version.</summary>
    public void Seen(string id, string name, string maker, DeviceKind kind, string version)
    {
        lock (_gate)
        {
            _here.Add(id); _kinds[id] = (maker, kind); var all = new Dictionary<string, FirmwareRecord>(_c.Firmware);
            if (!all.TryGetValue(id, out var r)) all[id] = r = new FirmwareRecord(); if (r.Version != version) r.Checked = default;
            r.Name = name; r.Version = version; _c.Firmware = all;
        }
        Changed?.Invoke(); _timer.Change(4000, 3600_000);
    }
    public FirmwareRecord? Of(string id) { lock (_gate) return _here.Contains(id) ? _c.Firmware.GetValueOrDefault(id) : null; }
    public IReadOnlyList<(string Id, FirmwareRecord Record)> Receivers { get { lock (_gate) return _here.Where(i => i.StartsWith("receptor-") && _c.Firmware.ContainsKey(i)).Select(i => (i, _c.Firmware[i])).ToList(); } }

    /// <param name="now">Whatever was looked up today.</param>
    public void Check(bool now)
    {
        if (!_c.Online || Interlocked.Exchange(ref _busy, 1) == 1) return;
        Task.Run(async () =>
        {
            try
            {
                List<(string Id, FirmwareRecord R, string Maker, DeviceKind Kind)> due;
                lock (_gate) due = _here.Where(i => now || DateTime.Now - _c.Firmware[i].Checked > TimeSpan.FromHours(24)).Select(i => (i, _c.Firmware[i], _kinds[i].Maker, _kinds[i].Kind)).ToList();
                foreach (var maker in due.GroupBy(d => d.Maker))
                {
                    List<Published> list = new(); string page = "";
                    try
                    {
                        if (maker.Key == "Logitech") list = await Logitech(maker.Select(m => m.R.Name)); else if (maker.Key == "Corsair") page = await Net.Text(CorsairList);
                        Log.Write($"[Firmware] {maker.Key}: {(maker.Key == "Logitech" ? list.Count + " versiones publicadas" : page.Length + " caracteres")}");
                    }
                    catch (Exception ex) { Log.Write($"[Firmware] {maker.Key}: {ex.Message}"); if (maker.Key == "Logitech") continue; }
                    foreach (var d in maker)
                    {
                        string latest = Newest(list, d.R.Name, d.Kind, d.R.Version, d.Id.StartsWith("receptor-")) ?? "";
                        d.R.Latest = latest; d.R.Checked = DateTime.Now; d.R.Url = Tool(d.Maker, d.R.Name, page);
                        Log.Write($"[Firmware] {d.R.Name}: tiene {d.R.Version}, publicado {(latest == "" ? "no lo dice" : latest)}");
                        if (d.R.Old && d.R.Told != latest) { d.R.Told = latest; Found?.Invoke(d.R); }
                    }
                }
                if (due.Count > 0) Changed?.Invoke();
            }
            catch (Exception ex) { Log.Write("[Firmware] " + ex.Message); }
            finally { Volatile.Write(ref _busy, 0); }
        });
    }

    // ---- the makers' pages -----------------------------------------------------------------------

    internal sealed record Published(string Name, string Version, bool Receiver);
    private const string LogitechNotes = "https://marketplace.logi.com/releasenotes/ghub/en", CorsairList = "https://www.corsair.com/us/en/explorer/gamer/accessories/corsair-firmware-update-utility-everything-you-need-to-know/";

    private static async Task<List<Published>> Logitech(IEnumerable<string> names)
    {
        var all = Read(await Net.Text(LogitechNotes));
        // The same notes are in their help centre, which says less but in a simpler way.
        try { all.AddRange(Read(await Net.Text("https://support.logi.com/api/v2/help_center/articles/search.json?per_page=50&query=" + Uri.EscapeDataString("Logitech G HUB Firmware Updates ver")))); } catch (Exception ex) { Log.Write("[Firmware] ayuda de Logitech: " + ex.Message); }
        return all.Distinct().ToList();
    }

    /// <summary>Every "Device (Mouse ver: 1.2.3, Receiver ver: 4.5.6)" of a page, whatever it is wrapped in.</summary>
    internal static List<Published> Read(string page)
    {
        page = Regex.Replace(page, @"\\u([0-9a-fA-F]{4})", m => ((char)Convert.ToInt32(m.Groups[1].Value, 16)).ToString()); page = Regex.Replace(page, @"<[^>]{1,2000}>", "\n"); page = WebUtility.HtmlDecode(page).Replace("\\n", "\n").Replace("**", "");
        var l = new List<Published>();
        foreach (Match m in Regex.Matches(page, @"([A-Za-z][^\n()""\\:;.]{0,70}?)\s*\(\s*((?:[A-Za-z]+ )?ver[^)\n]{3,80})\)", RegexOptions.IgnoreCase))
        {
            string name = Regex.Replace(m.Groups[1].Value.Trim(' ', '-', '*'), @"\s+(FW update|DFU)\b.*$", "", RegexOptions.IgnoreCase);
            foreach (Match v in Regex.Matches(m.Groups[2].Value, @"(\d+)\.(\d+)\.(\d+)")) l.Add(new Published(name, v.Value, name.Contains("receiver", StringComparison.OrdinalIgnoreCase) || Regex.IsMatch(m.Groups[2].Value[..v.Index], @"receiver[^,/]*$", RegexOptions.IgnoreCase)));
        }
        return l;
    }

    /// <summary>The newest published for a device. Logitech's first number says which program it is; the
    /// smallest ones are shared by all the headsets, and there the name decides.</summary>
    internal static string? Newest(IEnumerable<Published> list, string name, DeviceKind kind, string version, bool receiver)
    {
        if (!Regex.IsMatch(version, @"^\d+\.\d+\.\d+$")) return null; int first = int.Parse(version.Split('.')[0]);
        static string Bare(string s) => Regex.Replace(s.ToLowerInvariant(), @"\b(logitech|g|wireless|gaming|headset|mouse|keyboard|lightspeed)\b|[^a-z0-9]", "");
        return list.Where(p => p.Receiver == receiver && int.Parse(p.Version.Split('.')[0]) == first && (first >= 10 || receiver || Bare(p.Name) == Bare(name))).Select(p => p.Version).OrderByDescending(v => v, Comparer<string>.Create(Compare)).FirstOrDefault();
    }

    internal static int Compare(string a, string b)
    {
        int[] N(string s) => s.Split('.').Select(x => int.TryParse(x, out int v) ? v : 0).Concat(new int[4]).Take(4).ToArray(); var x = N(a); var y = N(b);
        for (int i = 0; i < 4; i++) if (x[i] != y[i]) return x[i].CompareTo(y[i]); return 0;
    }

    /// <summary>Where the maker lets it be updated.</summary>
    internal static string Tool(string maker, string name, string corsairPage)
    {
        if (maker == "Logitech") return Regex.IsMatch(name, @"^(Logitech )?(MX|M\d|K\d|ERGO|Lift|Signature|Pebble|Wave|Zone)", RegexOptions.IgnoreCase) ? "https://www.logitech.com/software/logi-options-plus.html" : "https://www.logitechg.com/innovation/g-hub.html";
        if (maker != "Corsair") return "";
        static string Bare(string s) => Regex.Replace(s.ToLowerInvariant(), @"\b(corsair|rgb|wireless|gaming|headset|mouse|keyboard|mechanical|series)\b|[^a-z0-9]", "");
        string page = Regex.Replace(corsairPage, "<[^>]*>", "\n"), mine = Bare(name); var known = CorsairWeb.Split('|').Concat(page.Split('\n').Where(l => l.Length is > 2 and < 60)).Select(Bare);
        return mine.Length > 1 && known.Contains(mine) ? "https://www.corsair.com/firmware-updater/index.html#/home" : "https://www.corsair.com/icue";
    }
    private const string CorsairWeb = "HS55 WIRELESS|HS80 MAX WIRELESS|K100 RGB|K55 CORE RGB|K57 RGB WIRELESS|K65 RGB MINI|K70 CORE RGB|K70 CORE RGB TKL|K70 CORE RGB TKL WIRELESS|K70 MAX|K70 PRO RGB TKL|K70 RGB PRO|K70 RGB PRO MINI WIRELESS|K70 RGB TKL|KATAR ELITE WIRELESS|KATAR PRO XT|M55|M65 RGB ULTRA|M65 RGB ULTRA WIRELESS|MAKR 75|SABRE RGB PRO|SABRE RGB PRO WIRELESS|SCIMITAR ELITE WIRELESS SE|VIRTUOSO MAX WIRELESS|VOID MAX WIRELESS|VOID WIRELESS V2";

    /// <summary>For the rest, who looks after it.</summary>
    internal static string Elsewhere(DeviceKind kind, string name)
    {
        bool Has(params string[] w) => w.Any(x => name.Contains(x, StringComparison.OrdinalIgnoreCase));
        if (Has("airpods")) return "Su firmware se actualiza solo cerca de tu iPhone, mientras se cargan.";
        if (Has("xbox")) return "Su firmware se actualiza con la app Accesorios de Xbox, de la tienda de Windows.";
        if (Has("dualsense")) return "Su firmware se actualiza con la app PlayStation Accessories o en la consola.";
        if (Has("pro controller", "joy-con")) return "Su firmware se actualiza desde la consola Switch.";
        return kind == DeviceKind.Auriculares ? "Su firmware se actualiza con la app del fabricante en el móvil." : "";
    }
}
