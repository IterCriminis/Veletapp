using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Veletapp.Core;

/// <summary>Reads public pages. Nothing about the person is ever sent.</summary>
internal static class Net
{
    private static readonly HttpClient Client = Make();
    private static HttpClient Make()
    {
        var c = new HttpClient(new SocketsHttpHandler { AutomaticDecompression = System.Net.DecompressionMethods.All, PooledConnectionLifetime = TimeSpan.FromMinutes(5) }) { Timeout = TimeSpan.FromSeconds(30) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) Veletapp"); c.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en"); return c;
    }

    public static async Task<string> Text(string url, int max = 6_000_000)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme != "https") throw new IOException("la dirección no empieza por https://");
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        using var r = await Client.GetAsync(u, HttpCompletionOption.ResponseHeadersRead, stop.Token).ConfigureAwait(false);
        if (!r.IsSuccessStatusCode) throw new IOException($"la web contesta {(int)r.StatusCode}");
        await using var s = await r.Content.ReadAsStreamAsync(stop.Token).ConfigureAwait(false); var all = new MemoryStream(); var b = new byte[65536]; int n;
        while ((n = await s.ReadAsync(b, stop.Token).ConfigureAwait(false)) > 0) { all.Write(b, 0, n); if (all.Length > max) throw new IOException("es demasiado grande"); }
        return Encoding.UTF8.GetString(all.GetBuffer(), 0, (int)all.Length);
    }

    /// <summary>A big file, saying how much has arrived.</summary>
    public static async Task<byte[]> Bytes(string url, int max, Action<int> progress)
    {
        if (!url.StartsWith("https://")) throw new IOException("la dirección no empieza por https://");
        using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(20)); using var r = await Client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, stop.Token).ConfigureAwait(false);
        if (!r.IsSuccessStatusCode) throw new IOException($"la web contesta {(int)r.StatusCode}"); long all = r.Content.Headers.ContentLength ?? 0; int said = -1;
        await using var s = await r.Content.ReadAsStreamAsync(stop.Token).ConfigureAwait(false); var o = new MemoryStream(); var b = new byte[131072]; int n;
        while ((n = await s.ReadAsync(b, stop.Token).ConfigureAwait(false)) > 0)
        { o.Write(b, 0, n); if (o.Length > max) throw new IOException("es demasiado grande"); int p = all > 0 ? (int)(o.Length * 100 / all) : 0; if (p / 5 != said / 5 || said < 0) progress(said = p); }
        return o.ToArray();
    }

    /// <summary>The file itself, when what was pasted is the page that shows it.</summary>
    internal static string Direct(string url)
    {
        url = url.Trim(); if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) return url;
        var p = u.AbsolutePath.Trim('/').Split('/');
        if (u.Host == "github.com" && p.Length > 4 && p[2] is "blob" or "raw") return "https://raw.githubusercontent.com/" + p[0] + "/" + p[1] + "/" + string.Join("/", p[3..]);
        if (u.Host == "gist.github.com" && p.Length == 2) return url.TrimEnd('/') + "/raw";
        return url;
    }
}
