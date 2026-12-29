using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Veletapp.Core;

/// <summary>Looks once a day for a newer Veletapp in its GitHub page and, when the person asks, puts it
/// in place of this one. The old one stays next to it until the new one has started.</summary>
internal sealed class Updater : IDisposable
{
    internal sealed record Release(string Version, string Zip, string Hash, string Page);
    private readonly Config _c; private readonly Timer _timer; private int _busy;
    public event Action? Changed; public event Action<Release>? Found;
    /// <summary>A newer one, or null.</summary>
    public Release? New { get; private set; }
    public string Status { get; private set; } = "";
    public bool Working { get; private set; }

    public static string Mine => typeof(Updater).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    public Updater(Config c) { _c = c; CleanUp(); _timer = new Timer(_ => { if (_c.Online && DateTime.Now - _c.UpdateChecked > TimeSpan.FromHours(24)) _ = Check(); }, null, 20_000, 3600_000); }
    public void Dispose() => _timer.Dispose();

    public async Task Check()
    {
        if (Report.Repo == "" || Interlocked.Exchange(ref _busy, 1) == 1) return;
        try
        {
            var r = Read(await Net.Text($"https://api.github.com/repos/{Report.Repo}/releases/latest").ConfigureAwait(false)); _c.UpdateChecked = DateTime.Now;
            New = r is not null && Devices.Firmware.Compare(r.Version, Mine) > 0 ? r : null; Status = New is null ? "Tienes la última versión." : ""; Log.Write($"[Versión] tengo la {Mine}, publicada {r?.Version ?? "ninguna"}");
            if (New is { } n && _c.UpdateTold != n.Version) { _c.UpdateTold = n.Version; Found?.Invoke(n); }
        }
        catch (Exception ex) { Status = "No se ha podido mirar: " + ex.Message; Log.Write("[Versión] " + ex.Message); }
        finally { Volatile.Write(ref _busy, 0); Changed?.Invoke(); }
    }

    /// <summary>GitHub's answer; only files from the project's own releases count.</summary>
    internal static Release? Read(string json)
    {
        using var d = JsonDocument.Parse(json); var o = d.RootElement; string tag = o.GetProperty("tag_name").GetString() ?? ""; if (!Regex.IsMatch(tag, @"^v\d+\.\d+\.\d+$")) return null;
        string from = $"https://github.com/{Report.Repo}/releases/download/{tag}/"; string File(string name) => o.GetProperty("assets").EnumerateArray().Select(a => a.GetProperty("browser_download_url").GetString() ?? "").FirstOrDefault(u => u == from + name) ?? "";
        return new Release(tag[1..], File("Veletapp.zip"), File("Veletapp.zip.sha256"), $"https://github.com/{Report.Repo}/releases/tag/{tag}");
    }

    /// <summary>Downloads the new one, checks it and leaves it in this one's place. True = start it and leave.</summary>
    public async Task<bool> Install()
    {
        if (New is not { } n || Working) return false; if (n.Zip == "" || n.Hash == "") { Status = "La descarga aún se está preparando. Prueba dentro de unos minutos."; Changed?.Invoke(); return false; }
        Working = true;
        try
        {
            Say("Descargando la versión " + n.Version + "…"); string want = (await Net.Text(n.Hash, 1000).ConfigureAwait(false)).Trim().Split(' ')[0];
            var zip = await Net.Bytes(n.Zip, 300_000_000, p => Say($"Descargando la versión {n.Version}: {p} %")).ConfigureAwait(false);
            if (!want.Equals(Convert.ToHexString(SHA256.HashData(zip)), StringComparison.OrdinalIgnoreCase)) throw new IOException("la descarga ha llegado dañada");
            Swap(zip, Environment.ProcessPath!); Log.Write("[Versión] instalada la " + n.Version); Say("Instalada. Abriendo la nueva…"); return true;
        }
        catch (Exception ex) { Log.Write("[Versión] " + ex); Say("No se ha podido actualizar: " + ex.Message); return false; }
        finally { Working = false; Changed?.Invoke(); }
        void Say(string s) { Status = s; Changed?.Invoke(); }
    }

    /// <summary>Windows doesn't let a running program be overwritten, but it does let it be renamed.</summary>
    internal static void Swap(byte[] zip, string program)
    {
        string fresh = program + ".nueva", old = program + ".anterior";
        using (var z = new ZipArchive(new MemoryStream(zip)))
        {
            var e = z.Entries.FirstOrDefault(x => x.FullName == "Veletapp.exe") ?? throw new IOException("la descarga no trae el programa");
            using var from = e.Open(); using var to = File.Create(fresh); from.CopyTo(to);
        }
        using (var f = File.OpenRead(fresh)) if (f.ReadByte() != 'M' || f.ReadByte() != 'Z') throw new IOException("la descarga no es un programa");
        File.Delete(old); File.Move(program, old);
        try { File.Move(fresh, program); } catch { File.Move(old, program); throw; }
    }

    private static void CleanUp() { foreach (string s in new[] { ".anterior", ".nueva" }) try { File.Delete(Environment.ProcessPath + s); } catch { } }
}
