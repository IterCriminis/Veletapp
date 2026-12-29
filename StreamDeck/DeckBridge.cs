using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Veletapp.Core;

namespace Veletapp.StreamDeck;

/// <summary>A small door for the Stream Deck plugin: a WebSocket that only this PC can reach and
/// only opens with the key written into the plugin when Veletapp installs it.</summary>
internal sealed class DeckBridge : IDisposable
{
    private readonly Config _cfg; private readonly Func<string> _state; private readonly Action<string, string> _order;
    private readonly CancellationTokenSource _stop = new(); private TcpListener? _listener; private int _clients;

    public bool PluginConnected => _clients > 0;
    public string? Problem { get; private set; }

    public DeckBridge(Config cfg, Func<string> state, Action<string, string> order)
    { _cfg = cfg; _state = state; _order = order; Refresh(); _ = Task.Run(Listen); }

    private async Task Listen()
    {
        try
        {
            _listener = new TcpListener(IPAddress.Loopback, _cfg.StreamDeckPort); _listener.Start();
            while (!_stop.IsCancellationRequested)
            {
                var c = await _listener.AcceptTcpClientAsync(_stop.Token);
                _ = Task.Run(async () => { using (c) try { await Serve(c); } catch (Exception ex) when (ex is IOException or WebSocketException or OperationCanceledException or SocketException or JsonException) { } catch (Exception ex) { Log.Write("[Stream Deck] " + ex); } });
            }
        }
        catch (OperationCanceledException) { }
        catch (SocketException ex) { Problem = $"el puerto {_cfg.StreamDeckPort} está ocupado"; Log.Write("[Stream Deck] " + ex.Message); }
        catch (ObjectDisposedException) { }
    }

    private async Task Serve(TcpClient c)
    {
        var s = c.GetStream();
        using var hurry = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token); hurry.CancelAfter(3000);
        string request = await ReadHead(s, hurry.Token);
        if (Accept(request, _cfg.StreamDeckKey) is not { } accept || !_cfg.StreamDeck)
        { await s.WriteAsync("HTTP/1.1 403 Forbidden\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray()); return; }
        await s.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " + accept + "\r\n\r\n"));

        using var ws = WebSocket.CreateFromStream(s, true, null, TimeSpan.FromSeconds(30));
        using var end = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        using var nudge = new SemaphoreSlim(0);
        Interlocked.Increment(ref _clients); Log.Write("[Stream Deck] plugin conectado");
        try
        {
            var send = Task.Run(async () =>
            {
                while (ws.State == WebSocketState.Open && _cfg.StreamDeck)
                {
                    await ws.SendAsync(Encoding.UTF8.GetBytes(_state()), WebSocketMessageType.Text, true, end.Token);
                    await nudge.WaitAsync(1000, end.Token);
                }
            });
            var buf = new byte[4096];
            while (ws.State == WebSocketState.Open)
            {
                var r = await ws.ReceiveAsync(buf, end.Token);
                if (r.MessageType == WebSocketMessageType.Close || !r.EndOfMessage) break;
                using var j = JsonDocument.Parse(buf.AsMemory(0, r.Count));
                _order(j.RootElement.GetProperty("orden").GetString() ?? "", j.RootElement.GetProperty("valor").GetString() ?? "");
                nudge.Release();
            }
            end.Cancel(); try { await send; } catch { }
        }
        finally { Interlocked.Decrement(ref _clients); Log.Write("[Stream Deck] plugin desconectado"); }
    }

    private static async Task<string> ReadHead(Stream s, CancellationToken stop)
    {
        var all = new List<byte>(); var one = new byte[1];
        while (all.Count < 8192)
        {
            if (await s.ReadAsync(one, stop) == 0) throw new IOException();
            all.Add(one[0]);
            int n = all.Count;
            if (n >= 4 && all[n - 1] == 10 && all[n - 2] == 13 && all[n - 3] == 10 && all[n - 4] == 13) return Encoding.ASCII.GetString(all.ToArray());
        }
        throw new IOException();
    }

    /// <summary>The handshake's answer, or null when the request isn't ours to accept. Web pages can
    /// also open connections to this PC: they are recognised by their origin and turned away.</summary>
    internal static string? Accept(string request, string key)
    {
        var lines = request.Split("\r\n");
        if (key.Length < 16 || !lines[0].StartsWith("GET /?clave=")) return null;
        byte[] given = Encoding.ASCII.GetBytes(lines[0]["GET /?clave=".Length..].Split(' ')[0]);
        if (!CryptographicOperations.FixedTimeEquals(given, Encoding.ASCII.GetBytes(key))) return null;
        string? Header(string n) => lines.Skip(1).FirstOrDefault(l => l.StartsWith(n + ":", StringComparison.OrdinalIgnoreCase))?[(n.Length + 1)..].Trim();
        if (Header("Origin") is { } o && o.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return null;
        return Header("Sec-WebSocket-Key") is { } k ? Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(k + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11"))) : null;
    }

    public void Dispose() { _stop.Cancel(); _listener?.Stop(); }

    // ---- installing the plugin -------------------------------------------------------------

    private static string PluginsFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Elgato", "StreamDeck", "Plugins");
    public static bool StreamDeckPresent => Directory.Exists(PluginsFolder);
    public static bool Installed => File.Exists(Path.Combine(PluginsFolder, "com.veletapp.streamdeck.sdPlugin", "manifest.json"));

    /// <summary>An installed plugin follows Veletapp's own version.</summary>
    private void Refresh()
    {
        try
        {
            if (!Installed) return; using var s = new StreamReader(typeof(DeckBridge).Assembly.GetManifestResourceStream("plugin/manifest.json")!);
            if (s.ReadToEnd() != File.ReadAllText(Path.Combine(PluginsFolder, "com.veletapp.streamdeck.sdPlugin", "manifest.json"))) Install();
        }
        catch (Exception ex) { Log.Write("[Stream Deck] no se ha podido actualizar el plugin: " + ex.Message); }
    }

    /// <summary>Writes the plugin where the Stream Deck program looks for them. It is picked up the
    /// next time that program starts.</summary>
    public void Install()
    {
        string to = Path.Combine(PluginsFolder, "com.veletapp.streamdeck.sdPlugin");
        const string prefix = "plugin/";
        var asm = typeof(DeckBridge).Assembly;
        foreach (string name in asm.GetManifestResourceNames().Where(n => n.StartsWith(prefix)))
        {
            string file = Path.Combine(to, name[prefix.Length..].Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            using var from = asm.GetManifestResourceStream(name)!; using var o = File.Create(file); from.CopyTo(o);
        }
        File.WriteAllText(Path.Combine(to, "conexion.js"), $"const VELETAPP = {{ port: {_cfg.StreamDeckPort}, key: \"{_cfg.StreamDeckKey}\" }};\n");
        Log.Write("[Stream Deck] plugin instalado en " + to);
    }
}
