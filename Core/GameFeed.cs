using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Veletapp.Core;

/// <summary>How the game is going, from 0 to 1; negative = the game doesn't say.</summary>
internal sealed record GameState(double Health, double Ammo = -1, double Mana = -1, double Flash = 0, double Burn = 0, bool Dead = false, bool Bomb = false)
{
    /// <summary>Goals of the blue and the orange team, and their colours.</summary>
    public (int Blue, int Orange)? Score { get; init; }
    public int BlueColor { get; init; } = Rocket.Blue; public int OrangeColor { get; init; } = Rocket.Orange;
    /// <summary>What is left in the tank, and how hard it is being pushed (more than 1 = emergency power).</summary>
    public double Fuel { get; init; } = -1; public double Throttle { get; init; } = -1;
    public double Boost { get; init; } = -1; public double G { get; init; }
    /// <summary>Seconds left in the match.</summary>
    public double Left { get; init; } = -1; public bool Overtime { get; init; }
}

/// <summary>Listens to the games that tell how they are going by the means their own makers offer: Valve's
/// game state integration (Counter-Strike 2, Dota 2), Riot's local service (League of Legends), Psyonix's Stats API
/// (Rocket League) and the page War Thunder serves on this PC.
/// Nothing is read from the game's memory, so there is nothing for an anti-cheat to object to.</summary>
internal sealed class GameFeed : IDisposable
{
    private readonly Config _c; private readonly Func<string?> _front; private readonly CancellationTokenSource _stop = new(); private TcpListener? _door;
    private volatile GameState? _last; private long _at, _bombAt, _goalAt = long.MinValue / 2; private volatile int _goal; private readonly HttpClient _riot;
    public string? Problem { get; private set; }
    public string Heard { get; private set; } = "";

    public GameFeed(Config c, Func<string?> front)
    {
        _c = c; _front = front;
        // Riot's service signs itself; it is only ever asked on this very PC and nothing secret is sent.
        _riot = new HttpClient(new HttpClientHandler { ServerCertificateCustomValidationCallback = (m, _, _, _) => m.RequestUri?.Host == "127.0.0.1" }) { Timeout = TimeSpan.FromSeconds(2) };
        _ = Task.Run(Listen); _ = Task.Run(AskRiot); _ = Task.Run(AskWarThunder); _ = Task.Run(FollowRocket);
    }

    /// <summary>Only while the game is in front and has spoken lately.</summary>
    public GameState? Now => _c.GameLights && _last is { } g && Environment.TickCount64 - Volatile.Read(ref _at) < 12_000 && IsGame(_front()) ? g : null;
    /// <summary>Seconds since the bomb was planted.</summary>
    public double BombFor => (Environment.TickCount64 - Volatile.Read(ref _bombAt)) / 1000.0;
    /// <summary>Seconds since the last goal, and the colour of who scored it.</summary>
    public double GoalFor => (Environment.TickCount64 - Volatile.Read(ref _goalAt)) / 1000.0;
    public int GoalColor => _goal;
    internal static bool IsGame(string? program) => program is not null && Known.Contains(program);
    private static readonly HashSet<string> Known = new(StringComparer.OrdinalIgnoreCase) { "cs2", "dota2", "League of Legends", "RocketLeague", "aces" };
    private bool InFront(string program) => _c.GameLights && program.Equals(_front(), StringComparison.OrdinalIgnoreCase);

    private void Take(GameState? g, string from) { if (g is { Bomb: true } && _last is not { Bomb: true }) Volatile.Write(ref _bombAt, Environment.TickCount64);
        if (g is not null && Scored(_last, g) is { } color) { _goal = color; Volatile.Write(ref _goalAt, Environment.TickCount64); }
        _last = g; Volatile.Write(ref _at, Environment.TickCount64); if (Heard != from) { Heard = from; Log.Write("[Juegos] datos de " + from); } }

    /// <summary>The colour of the team that has just scored; null = nobody has.</summary>
    internal static int? Scored(GameState? before, GameState now)
    {
        if (before?.Score is not { } a || now.Score is not { } b) return null;
        return (b.Blue - a.Blue, b.Orange - a.Orange) switch { (1, 0) => now.BlueColor, (0, 1) => now.OrangeColor, _ => null };
    }

    // ---- Valve ---------------------------------------------------------------------------------

    private async Task Listen()
    {
        try
        {
            _door = new TcpListener(IPAddress.Loopback, _c.GamePort); _door.Start();
            while (!_stop.IsCancellationRequested) { var t = await _door.AcceptTcpClientAsync(_stop.Token); _ = Task.Run(async () => { using (t) try { await Serve(t.GetStream()); } catch (Exception ex) when (ex is IOException or OperationCanceledException or SocketException or JsonException or FormatException or InvalidOperationException) { } catch (Exception ex) { Log.Write("[Juegos] " + ex.Message); } }); }
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException) { }
        catch (SocketException ex) { Problem = $"el puerto {_c.GamePort} está ocupado"; Log.Write("[Juegos] " + ex.Message); }
    }

    /// <summary>The game keeps the line open and sends one message after another.</summary>
    private async Task Serve(NetworkStream s)
    {
        while (!_stop.IsCancellationRequested)
        {
            using var hurry = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token); hurry.CancelAfter(60_000);
            var head = new List<byte>(); var one = new byte[1];
            while (head.Count < 4 || !(head[^1] == 10 && head[^2] == 13 && head[^3] == 10 && head[^4] == 13)) { if (head.Count > 8000 || await s.ReadAsync(one, hurry.Token) == 0) return; head.Add(one[0]); }
            string h = Encoding.ASCII.GetString(head.ToArray()); int length = Regex.Match(h, @"(?im)^content-length:\s*(\d{1,7})\s*$") is { Success: true } m ? int.Parse(m.Groups[1].Value) : 0; if (length is 0 or > 500_000 || !h.StartsWith("POST ")) return;
            var body = new byte[length]; await s.ReadExactlyAsync(body, hurry.Token); await s.WriteAsync("HTTP/1.1 200 OK\r\nContent-Length: 0\r\n\r\n"u8.ToArray(), hurry.Token);
            string text = Encoding.UTF8.GetString(body); if (!Allowed(text, _c.GameKey)) return; var (g, from) = Valve(text); if (from != "") Take(g, from);
        }
    }

    internal static bool Allowed(string json, string key)
    {
        using var d = JsonDocument.Parse(json); string given = At(d.RootElement, "auth", "token") is { ValueKind: JsonValueKind.String } t ? t.GetString()! : "";
        return key.Length >= 16 && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(given), Encoding.UTF8.GetBytes(key));
    }

    internal static JsonElement? At(JsonElement e, params string[] path) { foreach (string p in path) if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(p, out e)) return null; return e; }
    internal static double Num(JsonElement e, double otherwise, params string[] path) => At(e, path) is { ValueKind: JsonValueKind.Number } v ? v.GetDouble() : otherwise;
    internal static string Str(JsonElement e, params string[] path) => At(e, path) is { ValueKind: JsonValueKind.String } v ? v.GetString()! : "";

    /// <summary>What a message says and which game sent it; no state = in a menu, or watching somebody else.</summary>
    internal static (GameState?, string) Valve(string json)
    {
        using var d = JsonDocument.Parse(json); var o = d.RootElement; double app = Num(o, 0, "provider", "appid");
        if (app == 570)
        {
            if (Str(o, "map", "game_state") != "DOTA_GAMERULES_STATE_GAME_IN_PROGRESS" || Num(o, -1, "hero", "health_percent") is < 0 and var _) return (null, "Dota 2");
            return (new GameState(Num(o, 0, "hero", "health_percent") / 100, Mana: Num(o, 0, "hero", "mana_percent") / 100, Dead: At(o, "hero", "alive") is { ValueKind: JsonValueKind.False }), "Dota 2");
        }
        if (app != 730) return (null, "");
        if (Str(o, "player", "activity") is "menu" or "" || At(o, "player", "state") is null || Str(o, "player", "steamid") != Str(o, "provider", "steamid")) return (null, "Counter-Strike 2");
        double ammo = -1;
        if (At(o, "player", "weapons") is { ValueKind: JsonValueKind.Object } w)
            foreach (var x in w.EnumerateObject()) if (Str(x.Value, "state") is "active" or "reloading" && Num(x.Value, 0, "ammo_clip_max") is > 0 and var max) ammo = Num(x.Value, 0, "ammo_clip") / max;
        double life = Num(o, 0, "player", "state", "health") / 100;
        return (new GameState(life, ammo, -1, Num(o, 0, "player", "state", "flashed") / 255, Num(o, 0, "player", "state", "burning") / 255, life <= 0, Str(o, "round", "bomb") == "planted"), "Counter-Strike 2");
    }

    // ---- Riot ----------------------------------------------------------------------------------

    private async Task AskRiot()
    {
        while (!_stop.IsCancellationRequested)
            try
            {
                if (!InFront("League of Legends")) { await Task.Delay(2000, _stop.Token); continue; }
                Take(Riot(await _riot.GetStringAsync("https://127.0.0.1:2999/liveclientdata/activeplayer", _stop.Token)), "League of Legends"); await Task.Delay(300, _stop.Token);
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested) { return; }
            catch { try { await Task.Delay(3000, _stop.Token); } catch { return; } }        // still loading, or in the menus
    }

    internal static GameState? Riot(string json)
    {
        using var d = JsonDocument.Parse(json); if (At(d.RootElement, "championStats") is not { } s || Num(s, 0, "maxHealth") is <= 0) return null;
        double life = Num(s, 0, "currentHealth") / Num(s, 1, "maxHealth"), max = Num(s, 0, "resourceMax");
        return new GameState(Math.Clamp(life, 0, 1), Mana: max > 0 ? Math.Clamp(Num(s, 0, "resourceValue") / max, 0, 1) : -1, Dead: life <= 0);
    }

    // ---- War Thunder ---------------------------------------------------------------------------

    private readonly WarThunder _thunder = new();

    private async Task AskWarThunder()
    {
        while (!_stop.IsCancellationRequested)
            try
            {
                if (!InFront("aces")) { await Task.Delay(2000, _stop.Token); continue; }
                string page = $"http://127.0.0.1:{_c.ThunderPort}/", dials = await _riot.GetStringAsync(page + "indicators", _stop.Token);
                Take(_thunder.Read(dials, WarThunder.Flies(dials) ? await _riot.GetStringAsync(page + "state", _stop.Token) : "{}"), "War Thunder"); await Task.Delay(150, _stop.Token);
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested) { return; }
            catch { try { await Task.Delay(3000, _stop.Token); } catch { return; } }        // still loading
    }

    // ---- Rocket League -------------------------------------------------------------------------

    private async Task FollowRocket()
    {
        while (!_stop.IsCancellationRequested)
            try
            {
                if (!InFront("RocketLeague")) { await Task.Delay(2000, _stop.Token); continue; }
                using var line = new TcpClient(AddressFamily.InterNetwork); await line.ConnectAsync(IPAddress.Loopback, _c.RocketPort, _stop.Token);
                string me = Rocket.SteamPlayer(); var s = line.GetStream(); var bytes = new byte[16384]; var letters = new char[16384]; var utf = Encoding.UTF8.GetDecoder(); var heap = new StringBuilder();
                while (true)
                {
                    int n = await s.ReadAsync(bytes, _stop.Token); if (n == 0) break;
                    heap.Append(letters, 0, utf.GetChars(bytes, 0, n, letters, 0));
                    foreach (string message in Rocket.Split(heap)) try { if (Rocket.Read(message, me, out var g)) Take(g, "Rocket League"); } catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException) { }
                    if (heap.Length > 1_000_000) heap.Clear();
                }
                Take(null, "Rocket League"); await Task.Delay(2000, _stop.Token);
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested) { return; }
            catch { try { await Task.Delay(3000, _stop.Token); } catch { return; } }        // not prepared, or still loading
    }

    /// <summary>Asks Rocket League to tell how the match goes: it is off until its settings file says how often.</summary>
    /// <returns>Whether the game is on this PC.</returns>
    public bool PrepareRocket()
    {
        bool done = false; Exception? trouble = null;
        foreach (string file in Rocket.Settings(Libraries()))
            try
            {
                string text = ""; Encoding kind = new UTF8Encoding(false);
                if (File.Exists(file)) using (var r = new StreamReader(file, kind, true)) { text = r.ReadToEnd(); kind = r.CurrentEncoding; }
                var (now, port) = Rocket.TurnOn(text); if (now != text) { if (text != "" && !File.Exists(file + ".veletapp-copia")) File.Copy(file, file + ".veletapp-copia"); File.WriteAllText(file, now, kind); }
                if (!done) _c.RocketPort = port; done = true; Log.Write("[Juegos] preparado Rocket League: " + file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { trouble = ex; Log.Write("[Juegos] " + ex.Message); }
        return done || trouble is null ? done : throw trouble;
    }

    // ---- telling Valve's games where we are ----------------------------------------------------

    internal static string Note(int port, string key) => "\"Veletapp\"\n{\n  \"uri\" \"http://127.0.0.1:" + port + "/\"\n  \"timeout\" \"5.0\"\n  \"buffer\" \"0.1\"\n  \"throttle\" \"0.1\"\n  \"heartbeat\" \"5.0\"\n  \"auth\"\n  {\n    \"token\" \"" + key + "\"\n  }\n  \"data\"\n  {\n"
        + string.Concat(new[] { "provider", "map", "round", "player_id", "player_state", "player_weapons", "player", "hero" }.Select(x => $"    \"{x}\" \"1\"\n")) + "  }\n}\n";

    /// <summary>Leaves a small text file in each of Valve's games on this PC; they read it when they start.</summary>
    /// <returns>The games found.</returns>
    public IReadOnlyList<string> Prepare()
    {
        var done = new List<string>();
        foreach (string lib in Libraries())
            foreach (var (name, folder, sub) in new[] { ("Counter-Strike 2", @"Counter-Strike Global Offensive\game\csgo\cfg", ""), ("Dota 2", @"dota 2 beta\game\dota\cfg", "gamestate_integration") })
            {
                string at = Path.Combine(lib, "steamapps", "common", folder); if (!Directory.Exists(at)) continue; if (sub != "") Directory.CreateDirectory(at = Path.Combine(at, sub));
                File.WriteAllText(Path.Combine(at, "gamestate_integration_veletapp.cfg"), Note(_c.GamePort, _c.GameKey)); done.Add(name); Log.Write("[Juegos] preparado " + name);
            }
        return done;
    }

    private static IEnumerable<string> Libraries()
    {
        using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"); if (k?.GetValue("SteamPath") is not string steam) return Array.Empty<string>();
        string list = Path.Combine(steam, "steamapps", "libraryfolders.vdf"); return (File.Exists(list) ? Folders(File.ReadAllText(list)) : Array.Empty<string>()).Append(steam.Replace('/', '\\')).Distinct(StringComparer.OrdinalIgnoreCase);
    }
    internal static IEnumerable<string> Folders(string vdf) => Regex.Matches(vdf, "\"path\"\\s+\"([^\"]+)\"").Select(m => m.Groups[1].Value.Replace(@"\\", @"\")).ToArray();

    public void Dispose() { _stop.Cancel(); _door?.Stop(); _riot.Dispose(); }
}
