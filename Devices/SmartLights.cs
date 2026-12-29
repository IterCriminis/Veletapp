using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Veletapp.Core;
using Veletapp.Lighting;

namespace Veletapp.Devices;

/// <summary>Room lights following the picture over the home network, without the makers' apps or
/// clouds: Philips Hue (through its bridge), Xiaomi Yeelight ("LAN control" on) and Govee ("LAN
/// control" on). Slow lamps get fewer orders, always the newest colour.</summary>
internal sealed class SmartLights : IDisposable
{
    private readonly Config _cfg; private readonly Func<int[]> _picture;
    private readonly CancellationTokenSource _stop = new(); private readonly Dictionary<string, Lamp> _running = new(); private readonly object _gate = new();

    public string Status { get; private set; } = "";
    public bool Busy { get; private set; }
    public event Action? Changed;

    /// <param name="picture">The screen as Rim.W x Rim.H colours, brightness applied.</param>
    public SmartLights(Config cfg, Func<int[]> picture) { _cfg = cfg; _picture = picture; _ = Task.Run(Loop); }

    private static string Key(SmartLight l) => l.Brand + "/" + l.Id;
    public string? ProblemOf(SmartLight l) { lock (_gate) return _running.TryGetValue(Key(l), out var r) ? r.Problem : null; }

    private async Task Loop()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                List<SmartLight> want; lock (_cfg.Lights) want = _cfg.SmartLightsOn ? _cfg.Lights.Where(l => l.On).ToList() : new();
                var picture = _picture();
                lock (_gate)
                {
                    foreach (string gone in _running.Keys.Where(k => want.All(l => Key(l) != k)).ToList()) { _running[gone].Dispose(); _running.Remove(gone); }
                    int hue = want.Count(l => l.Brand == LightBrand.Hue);
                    foreach (var l in want)
                    {
                        if (!_running.TryGetValue(Key(l), out var r))
                            _running[Key(l)] = r = l.Brand switch { LightBrand.Hue => new HueLamp(_cfg, l), LightBrand.Xiaomi => new YeeLamp(l), _ => new GoveeLamp(l) };
                        r.PeriodMs = l.Brand == LightBrand.Hue ? Math.Max(100, 110 * hue) : 100;     // the bridge takes about ten orders a second in all
                        r.Colors = Environment.TickCount64 < _testUntil && _testing == Key(l) ? Sample(l) : ColorsFor(picture, l);
                    }
                }
            }
            catch (Exception ex) { Log.Write("[Lámparas] " + ex); }
            try { await Task.Delay(60, _stop.Token); } catch { }
        }
    }

    /// <summary>One colour, or one for each part of a strip.</summary>
    internal static int[] ColorsFor(int[] p, SmartLight l) => l.Zone switch
    {
        LightZone.Tira => Rim.Strip(p, l.From, l.To, l.Reverse, Math.Max(1, l.Parts)),
        LightZone.Izquierda => new[] { Rim.Area(p, 0, 5, 0, Rim.H) }, LightZone.Derecha => new[] { Rim.Area(p, Rim.W - 5, Rim.W, 0, Rim.H) },
        LightZone.Encima => new[] { Rim.Area(p, 0, Rim.W, 0, 3) }, LightZone.Debajo => new[] { Rim.Area(p, 0, Rim.W, Rim.H - 3, Rim.H) },
        LightZone.Centro => new[] { Rim.Strip(p, 0, 0, false, 1)[0] },              // from behind it spills over every edge
        _ => new[] { Rim.Area(p, 0, Rim.W, 0, Rim.H) },
    };

    private string _testing = ""; private long _testUntil;
    /// <summary>Shows for a moment which lamp it is and, in a strip, its beginning in green and its end in red.</summary>
    public void Test(SmartLight l) { _testing = Key(l); _testUntil = Environment.TickCount64 + 6000; }
    internal static int[] Sample(SmartLight l)
    {
        int n = l.Zone == LightZone.Tira ? Math.Max(1, l.Parts) : 1; if (n == 1) return new[] { Environment.TickCount64 / 700 % 2 == 0 ? 0x00FF00 : 0x0000FF };
        var c = new int[n]; int side = Math.Max(1, n / 5); for (int i = 0; i < n; i++) c[i] = i < side ? 0x00FF00 : i >= n - side ? 0xFF0000 : 0x000030; return c;
    }

    private const string ByHand = "mano:";
    /// <summary>For when the search doesn't find it. Null, or what is wrong.</summary>
    public string? Add(LightBrand brand, string address)
    {
        address = address.Trim(); if (!IPAddress.TryParse(address, out var ip) || !IsHome(ip)) return "Escribe la dirección que le da tu router, como 192.168.1.40.";
        if (brand == LightBrand.Xiaomi) address += ":55443";
        lock (_cfg.Lights) { if (_cfg.Lights.Any(l => l.Address == address)) return "Esa ya está en la lista."; _cfg.Lights.Add(new SmartLight { Brand = brand, Id = ByHand + address, Address = address, Name = (brand == LightBrand.Govee ? "Govee " : "Yeelight ") + ip, On = true }); }
        Changed?.Invoke(); return null;
    }
    public void Remove(SmartLight l) { lock (_cfg.Lights) _cfg.Lights.Remove(l); Changed?.Invoke(); }

    // ---- searching -------------------------------------------------------------------------

    /// <summary>Looks for lamps on the network and adds the new ones, switched off.</summary>
    public async Task Search()
    {
        if (Busy) return;
        Busy = true; Say("Buscando lámparas…");
        try
        {
            var parts = await Task.WhenAll(Safe(FindYeelight), Safe(FindGovee), Safe(FindHue));
            var found = parts.SelectMany(p => p).ToList(); int fresh = 0;
            lock (_cfg.Lights)
                foreach (var f in found)
                    if (_cfg.Lights.FirstOrDefault(l => Key(l) == Key(f) || l.Brand == f.Brand && l.Id == ByHand + l.Address && l.Address.Split(':')[0] == f.Address.Split(':')[0]) is { } old) { old.Address = f.Address; old.Id = f.Id; if (f.Rid != "") old.Rid = f.Rid; if (f.Parts > 0 && old.Parts == 0 || f.Brand == LightBrand.Hue) old.Parts = f.Parts; }    // it may have a new address
                    else { _cfg.Lights.Add(f); fresh++; }
            if (_hueNote is null) Say(found.Count == 0 ? "No he encontrado ninguna. Revisa que el «control por LAN» esté activado en la app de la lámpara." : $"Encontradas {found.Count}, nuevas {fresh}.");
            else Say(_hueNote);
        }
        finally { Busy = false; Changed?.Invoke(); }

        async Task<List<SmartLight>> Safe(Func<Task<List<SmartLight>>> f)
        { try { return await f(); } catch (Exception ex) { Log.Write("[Lámparas] búsqueda: " + ex.Message); return new(); } }
    }

    private string? _hueNote;
    private void Say(string s) { Status = s; Log.Write("[Lámparas] " + s); Changed?.Invoke(); }

    /// <summary>Sends a question to a multicast group from every network card and gathers the answers.</summary>
    private static async Task<List<(string Text, IPAddress From)>> Shout(string group, int port, string text, int listenPort, int ms)
    {
        var answers = new List<(string, IPAddress)>(); var data = Encoding.UTF8.GetBytes(text); var socks = new List<UdpClient>();
        try
        {
            foreach (var ip in LocalAddresses())
                try
                {
                    var u = new UdpClient(AddressFamily.InterNetwork); u.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                    u.Client.Bind(new IPEndPoint(ip, listenPort)); u.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, ip.GetAddressBytes());
                    socks.Add(u);
                    for (int i = 0; i < 2; i++) await u.SendAsync(data, data.Length, group, port);
                }
                catch (SocketException) { /* a card without network */ }
            using var end = new CancellationTokenSource(ms);
            await Task.WhenAll(socks.Select(async u =>
            {
                try { while (true) { var r = await u.ReceiveAsync(end.Token); lock (answers) answers.Add((Encoding.UTF8.GetString(r.Buffer), r.RemoteEndPoint.Address)); } }
                catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException) { }
            }));
        }
        finally { foreach (var u in socks) u.Dispose(); }
        return answers;
    }

    private static IEnumerable<IPAddress> LocalAddresses() => System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up && n.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Loopback)
        .SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(a => a.Address).Where(a => a.AddressFamily == AddressFamily.InterNetwork);

    private static async Task<List<SmartLight>> FindYeelight()
        => (await Shout("239.255.255.250", 1982, "M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1982\r\nMAN: \"ssdp:discover\"\r\nST: wifi_bulb\r\n", 0, 2500))
           .Select(a => ParseYeelight(a.Text)).OfType<SmartLight>().DistinctBy(l => l.Id).ToList();

    internal static SmartLight? ParseYeelight(string text)
    {
        var h = text.Split("\r\n").Select(l => l.Split(':', 2)).Where(p => p.Length == 2).GroupBy(p => p[0].Trim().ToLowerInvariant()).ToDictionary(g => g.Key, g => g.First()[1].Trim());
        if (!h.TryGetValue("location", out var loc) || !loc.StartsWith("yeelight://") || !h.TryGetValue("id", out var id)) return null;
        string name = h.GetValueOrDefault("name", "");
        try { if (name.Length > 0) name = Encoding.UTF8.GetString(Convert.FromBase64String(name)); } catch (FormatException) { }
        return new SmartLight { Brand = LightBrand.Xiaomi, Id = id, Address = loc["yeelight://".Length..], Name = name.Length > 0 ? name : "Yeelight " + h.GetValueOrDefault("model", "") };
    }

    private static async Task<List<SmartLight>> FindGovee()
        => (await Shout("239.255.255.250", 4001, "{\"msg\":{\"cmd\":\"scan\",\"data\":{\"account_topic\":\"reserve\"}}}", 4002, 2500))
           .Select(a => ParseGovee(a.Text)).OfType<SmartLight>().DistinctBy(l => l.Id).ToList();

    /// <summary>Colours at once of the models known to the OpenRGB project; the person can correct it.</summary>
    internal static int GoveeParts(string sku) => sku switch { "H6046" => 20, "H612F" => 12, "H619A" or "H70B1" or "H6069" => 20, "H61E5" => 27, "H607C" => 174, "H6022" => 132, _ => 0 };

    internal static SmartLight? ParseGovee(string text)
    {
        try
        {
            using var j = JsonDocument.Parse(text); var m = j.RootElement.GetProperty("msg");
            if (m.GetProperty("cmd").GetString() != "scan") return null;
            var d = m.GetProperty("data");
            return new SmartLight { Brand = LightBrand.Govee, Id = d.GetProperty("device").GetString()!, Address = d.GetProperty("ip").GetString()!, Name = "Govee " + (d.TryGetProperty("sku", out var s) ? s.GetString() : ""), Parts = GoveeParts(d.TryGetProperty("sku", out var k) ? k.GetString() ?? "" : "") };
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException) { return null; }
    }

    /// <summary>The bridge's certificate is its own, so it can't be checked like a web site's. That is
    /// only accepted for addresses of the home network.</summary>
    internal static readonly HttpClient Hue = new(new HttpClientHandler
    {
        ServerCertificateCustomValidationCallback = (r, _, _, e) => e == System.Net.Security.SslPolicyErrors.None || (r.RequestUri is { } u && IPAddress.TryParse(u.Host, out var ip) && IsHome(ip)),
        UseProxy = false,
    }) { Timeout = TimeSpan.FromSeconds(4) };

    internal static bool IsHome(IPAddress ip)
    {
        var b = ip.GetAddressBytes();
        return b.Length == 4 && (b[0] == 10 || (b[0] == 192 && b[1] == 168) || (b[0] == 172 && b[1] is >= 16 and < 32) || (b[0] == 169 && b[1] == 254));
    }

    private async Task<List<SmartLight>> FindHue()
    {
        _hueNote = null;
        string? ip = (await Shout("239.255.255.250", 1900, "M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 2\r\nST: ssdp:all\r\n\r\n", 0, 3000))
            .Where(a => a.Text.Contains("hue-bridgeid", StringComparison.OrdinalIgnoreCase)).Select(a => a.From.ToString()).FirstOrDefault() ?? (_cfg.HueBridge.Length > 0 ? _cfg.HueBridge : null);
        if (ip is null || !IPAddress.TryParse(ip, out var parsed) || !IsHome(parsed)) return new();
        if (ip != _cfg.HueBridge) _cfg.HueBridge = ip;

        if (_cfg.HueKey.Length == 0)
        {
            var r = await Hue.PostAsync($"https://{ip}/api", new StringContent("{\"devicetype\":\"veletapp#pc\"}", Encoding.UTF8, "application/json"));
            using var j = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
            if (j.RootElement[0].TryGetProperty("success", out var ok)) _cfg.HueKey = ok.GetProperty("username").GetString()!;
            else { _hueNote = "He encontrado tu puente Hue. Pulsa su botón redondo y, antes de 30 segundos, vuelve a buscar."; return new(); }
        }
        var list = ParseHue(await Hue.GetStringAsync($"https://{ip}/api/{_cfg.HueKey}/lights"), ip, out bool rejected);
        if (rejected) { _cfg.HueKey = ""; _hueNote = "El puente Hue ya no reconoce a Veletapp. Pulsa su botón y vuelve a buscar."; }
        else
            try
            {
                using var ask = new HttpRequestMessage(HttpMethod.Get, $"https://{ip}/clip/v2/resource/light"); ask.Headers.Add("hue-application-key", _cfg.HueKey);
                using var got = await Hue.SendAsync(ask); if (got.IsSuccessStatusCode) Gradients(await got.Content.ReadAsStringAsync(), list);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException) { Log.Write("[Lámparas] Hue, tiras: " + ex.Message); }
        return list;
    }

    /// <summary>Which ones can show several colours, from the bridge's newer list.</summary>
    internal static void Gradients(string json, List<SmartLight> list)
    {
        using var j = JsonDocument.Parse(json); if (!j.RootElement.TryGetProperty("data", out var data)) return;
        foreach (var l in data.EnumerateArray())
            if (l.TryGetProperty("id_v1", out var old) && l.TryGetProperty("id", out var id) && list.FirstOrDefault(x => old.GetString() == "/lights/" + x.Id) is { } mine)
            { mine.Rid = id.GetString() ?? ""; mine.Parts = l.TryGetProperty("gradient", out var g) && g.ValueKind == JsonValueKind.Object && g.TryGetProperty("points_capable", out var n) ? Math.Clamp(n.GetInt32(), 1, 9) : 1; }
    }

    internal static List<SmartLight> ParseHue(string json, string ip, out bool rejected)
    {
        rejected = false; var o = new List<SmartLight>();
        using var j = JsonDocument.Parse(json);
        if (j.RootElement.ValueKind != JsonValueKind.Object) { rejected = true; return o; }
        foreach (var l in j.RootElement.EnumerateObject())
            if (l.Value.TryGetProperty("state", out var st) && st.TryGetProperty("xy", out _))              // only lamps with colour
                o.Add(new SmartLight { Brand = LightBrand.Hue, Id = l.Name, Address = ip, Name = l.Value.TryGetProperty("name", out var n) ? n.GetString() ?? "Hue" : "Hue " + l.Name });
        return o;
    }

    public void Dispose()
    {
        _stop.Cancel();
        lock (_gate) { foreach (var l in _running.Values) l.Dispose(); _running.Clear(); }
    }
}

/// <summary>One lamp with its own pace: always sends the latest colour, skipping the ones between.</summary>
internal abstract class Lamp : IDisposable
{
    protected readonly CancellationTokenSource Stop = new();
    public volatile int[] Colors = { 0 }; public volatile int PeriodMs = 100;
    public int Color { get => Colors[0]; set => Colors = new[] { value }; }
    /// <summary>Some go back to their own colours unless told again.</summary>
    protected virtual int RepeatMs => int.MaxValue;
    public string? Problem { get; private set; }

    protected void Begin() => Task.Run(async () =>
    {
        int[]? sent = null; long at = 0; int failures = 0;
        while (!Stop.IsCancellationRequested)
        {
            var c = Colors;
            try { if (sent is null || !c.AsSpan().SequenceEqual(sent) || Environment.TickCount64 - at > RepeatMs) { await (c.Length == 1 ? Send(c[0]) : Send(c)); sent = c; at = Environment.TickCount64; failures = 0; Problem = null; } }
            catch (OperationCanceledException) when (Stop.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                sent = null; if (++failures == 3) { Problem = "no contesta"; Log.Write($"[Lámparas] {GetType().Name}: {ex.Message}"); }
                try { await Task.Delay(Math.Min(30000, 1000 * failures), Stop.Token); } catch { return; }
            }
            try { await Task.Delay(PeriodMs, Stop.Token); } catch { return; }
        }
    });

    protected abstract Task Send(int rgb);
    /// <summary>Several colours at once; those that can't show the average.</summary>
    protected virtual Task Send(int[] parts) => Send(Average(parts));
    internal static int Average(int[] c) => Lighting.Rgb.Pack(c.Average(x => x >> 16 & 255), c.Average(x => x >> 8 & 255), c.Average(x => x & 255));

    /// <summary>Lamps take a full-strength colour and a brightness apart.</summary>
    internal static (int Rgb, int Percent) Split(int c)
    {
        int m = Math.Max((c >> 16) & 255, Math.Max((c >> 8) & 255, c & 255));
        return m == 0 ? (0xFFFFFF, 1) : (Lighting.Rgb.Full(c), Math.Max(1, m * 100 / 255));
    }

    public virtual void Dispose() => Stop.Cancel();
}

internal sealed class HueLamp : Lamp
{
    private readonly Config _cfg; private readonly SmartLight _l;
    public HueLamp(Config cfg, SmartLight l) { _cfg = cfg; _l = l; Begin(); }

    protected override async Task Send(int rgb)
    {
        var (x, y) = Xy(rgb); int bri = Math.Max(1, Split(rgb).Percent * 254 / 100);
        string body = FormattableString.Invariant($"{{\"on\":true,\"bri\":{bri},\"xy\":[{x:F4},{y:F4}],\"transitiontime\":2}}");
        using var r = await SmartLights.Hue.PutAsync($"https://{_l.Address}/api/{_cfg.HueKey}/lights/{_l.Id}/state", new StringContent(body, Encoding.UTF8, "application/json"), Stop.Token);
        r.EnsureSuccessStatusCode();
    }

    protected override async Task Send(int[] parts)
    {
        if (_l.Rid == "") { await Send(Average(parts)); return; }
        using var m = new HttpRequestMessage(HttpMethod.Put, $"https://{_l.Address}/clip/v2/resource/light/{_l.Rid}") { Content = new StringContent(Gradient(parts), Encoding.UTF8, "application/json") }; m.Headers.Add("hue-application-key", _cfg.HueKey);
        using var r = await SmartLights.Hue.SendAsync(m, Stop.Token); r.EnsureSuccessStatusCode();
    }

    /// <summary>The bridge takes several colours but a single brightness for all of them.</summary>
    internal static string Gradient(int[] parts)
    {
        int top = parts.Max(c => Split(c).Percent);
        string points = string.Join(",", parts.Select(c => { var (x, y) = Xy(c); return FormattableString.Invariant($"{{\"color\":{{\"xy\":{{\"x\":{x:F4},\"y\":{y:F4}}}}}}}"); }));
        return $"{{\"on\":{{\"on\":true}},\"dimming\":{{\"brightness\":{top}}},\"dynamics\":{{\"duration\":200}},\"gradient\":{{\"points\":[{points}]}}}}";
    }

    /// <summary>sRGB to the CIE xy point the bridge works with.</summary>
    internal static (double X, double Y) Xy(int c)
    {
        double L(int v) { double s = v / 255.0; return s > 0.04045 ? Math.Pow((s + 0.055) / 1.055, 2.4) : s / 12.92; }
        double r = L((c >> 16) & 255), g = L((c >> 8) & 255), b = L(c & 255);
        double X = 0.4124 * r + 0.3576 * g + 0.1805 * b, Y = 0.2126 * r + 0.7152 * g + 0.0722 * b, Z = 0.0193 * r + 0.1192 * g + 0.9505 * b, s = X + Y + Z;
        return s < 1e-6 ? (0.3127, 0.3290) : (X / s, Y / s);
    }
}

/// <summary>Yeelight allows 60 orders a minute, unless it is asked to connect back to us ("music
/// mode"), which has no limit. When the firewall stops that, it falls back to the slow way.</summary>
internal sealed class YeeLamp : Lamp
{
    private readonly SmartLight _l; private TcpClient? _tcp; private bool _fast; private int _id; private long _lastSlow;
    public YeeLamp(SmartLight l) { _l = l; Begin(); }

    protected override async Task Send(int rgb)
    {
        if (_tcp is null) await Connect();
        if (!_fast)
        {
            long wait = _lastSlow + 2100 - Environment.TickCount64; if (wait > 0) await Task.Delay((int)wait, Stop.Token);
            rgb = Color; _lastSlow = Environment.TickCount64;
        }
        var (c, pct) = Split(rgb);
        try { await Order(_tcp!, "set_rgb", $"{c},\"smooth\",{(_fast ? 120 : 1500)}"); await Order(_tcp!, "set_bright", $"{pct},\"smooth\",{(_fast ? 120 : 1500)}"); }
        catch { _tcp?.Dispose(); _tcp = null; throw; }
    }

    private async Task Connect()
    {
        var at = IPEndPoint.Parse(_l.Address);
        var tcp = new TcpClient(at.AddressFamily) { NoDelay = true };   // the plain one mixes IPv4 and IPv6 and Windows won't listen on such an address
        try
        {
            using var hurry = CancellationTokenSource.CreateLinkedTokenSource(Stop.Token); hurry.CancelAfter(4000);
            await tcp.ConnectAsync(at, hurry.Token);
            _ = Drain(tcp);
            await Order(tcp, "set_power", "\"on\",\"smooth\",300");
            var mine = ((IPEndPoint)tcp.Client.LocalEndPoint!).Address;
            var door = new TcpListener(mine, 0); door.Start();
            try
            {
                await Order(tcp, "set_music", $"1,\"{mine}\",{((IPEndPoint)door.LocalEndpoint).Port}");
                using var w = CancellationTokenSource.CreateLinkedTokenSource(Stop.Token); w.CancelAfter(3000);
                var back = await door.AcceptTcpClientAsync(w.Token); back.NoDelay = true;
                if (!((IPEndPoint)back.Client.RemoteEndPoint!).Address.Equals(at.Address)) { back.Dispose(); throw new IOException("ha contestado otro equipo"); }
                _ = Drain(back); tcp.Dispose(); _tcp = back; _fast = true;
            }
            catch (OperationCanceledException) when (!Stop.IsCancellationRequested) { _tcp = tcp; _fast = false; Log.Write($"[Lámparas] {_l.Name}: modo lento (¿cortafuegos?)"); }
            finally { door.Stop(); }
        }
        catch { tcp.Dispose(); throw; }
    }

    private async Task Order(TcpClient t, string method, string args)
        => await t.GetStream().WriteAsync(Encoding.ASCII.GetBytes($"{{\"id\":{++_id},\"method\":\"{method}\",\"params\":[{args}]}}\r\n"), Stop.Token);

    /// <summary>Its answers aren't needed, but unread they would fill up and block the connection.</summary>
    private async Task Drain(TcpClient t) { var b = new byte[1024]; try { while (await t.GetStream().ReadAsync(b, Stop.Token) > 0) { } } catch { } }

    public override void Dispose() { base.Dispose(); _tcp?.Dispose(); }
}

internal sealed class GoveeLamp : Lamp
{
    private readonly UdpClient _udp = new(); private readonly IPEndPoint _at; private bool _on, _parts; private long _armed;
    public GoveeLamp(SmartLight l) { _at = new IPEndPoint(IPAddress.Parse(l.Address), 4003); Begin(); }

    protected override async Task Send(int rgb)
    {
        if (!_on) { await Order("turn", "\"value\":1"); _on = true; }
        if (_parts) { _parts = false; await Order("razer", Pt(Arm(false))); }
        var (c, pct) = Split(rgb);
        await Order("colorwc", $"\"color\":{{\"r\":{(c >> 16) & 255},\"g\":{(c >> 8) & 255},\"b\":{c & 255}}},\"colorTemInKelvin\":0");
        await Order("brightness", $"\"value\":{pct}");
    }

    // The maker's own programs paint each part this way; OpenRGB's code documents it.
    protected override int RepeatMs => _parts ? 1000 : int.MaxValue;
    protected override async Task Send(int[] parts)
    {
        if (!_on) { await Order("turn", "\"value\":1"); _on = true; }
        if (!_parts || Environment.TickCount64 - _armed > 20000) { if (!_parts) await Order("brightness", "\"value\":100"); await Order("razer", Pt(Arm(true))); _parts = true; _armed = Environment.TickCount64; }
        await Order("razer", Pt(Paint(parts)));
    }
    private static string Pt(byte[] b) => "\"pt\":\"" + Convert.ToBase64String(b) + "\"";
    internal static byte[] Arm(bool on) => Sealed(new byte[] { 0xBB, 0, 1, 0xB1, on ? (byte)1 : (byte)0 });
    internal static byte[] Paint(int[] c)
    {
        int n = Math.Min(c.Length, 255), size = 2 + 3 * n; var b = new byte[6 + 3 * n]; b[0] = 0xBB; b[1] = (byte)(size >> 8); b[2] = (byte)size; b[3] = 0xB0; b[5] = (byte)n;
        for (int i = 0; i < n; i++) { b[6 + 3 * i] = (byte)(c[i] >> 16); b[7 + 3 * i] = (byte)(c[i] >> 8); b[8 + 3 * i] = (byte)c[i]; }
        return Sealed(b);
    }
    private static byte[] Sealed(byte[] b) { byte x = 0; foreach (byte v in b) x ^= v; return b.Append(x).ToArray(); }

    private async Task Order(string cmd, string data) => await _udp.SendAsync(Encoding.ASCII.GetBytes($"{{\"msg\":{{\"cmd\":\"{cmd}\",\"data\":{{{data}}}}}}}"), _at, Stop.Token);
    public override void Dispose()
    {
        base.Dispose();
        if (_parts) try { var b = Encoding.ASCII.GetBytes($"{{\"msg\":{{\"cmd\":\"razer\",\"data\":{{{Pt(Arm(false))}}}}}}}"); _udp.Send(b, b.Length, _at); } catch (Exception ex) when (ex is SocketException or ObjectDisposedException) { }
        _udp.Dispose();
    }
}
