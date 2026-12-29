using System;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Veletapp.Core;

/// <summary>OBS Studio through its own WebSocket server (Tools, WebSocket server settings).
/// Connects while it is switched on in the settings and OBS is open.</summary>
internal sealed class Obs : IDisposable
{
    public static readonly (string Id, string Name)[] Orders =
    {
        ("ToggleRecord", "Grabar / parar"), ("ToggleRecordPause", "Pausar la grabación"), ("ToggleStream", "Emitir / parar"), ("ToggleVirtualCam", "Cámara virtual"), ("SaveReplayBuffer", "Guardar la repetición"), ("ToggleReplayBuffer", "Activar repeticiones"),
    };
    private readonly Config _c; private readonly CancellationTokenSource _stop = new(); private ClientWebSocket? _ws; private int _n; private readonly SemaphoreSlim _send = new(1);
    public bool Connected { get; private set; }
    public string Status { get; private set; } = "Desactivado";
    public string[] Scenes { get; private set; } = Array.Empty<string>();
    public string[] Inputs { get; private set; } = Array.Empty<string>();
    public bool Recording { get; private set; }
    public bool Streaming { get; private set; }

    public Obs(Config c) { _c = c; _ = Task.Run(Run); }

    private async Task Run()
    {
        while (!_stop.IsCancellationRequested)
        {
            if (!_c.Obs.On) Status = "Desactivado";
            else try { await Talk(); }
                catch (OperationCanceledException) when (_stop.IsCancellationRequested) { return; }
                catch (UnauthorizedAccessException) { Status = "La contraseña no es correcta"; }
                catch (Exception ex) when (ex is WebSocketException or IOException or JsonException or InvalidOperationException or OperationCanceledException or UriFormatException) { Status = "OBS no contesta. Ábrelo y activa su servidor WebSocket."; }
                catch (Exception ex) { Status = "Error: " + ex.Message; Log.Write("[OBS] " + ex); }
            Connected = false; _ws = null;
            try { await Task.Delay(4000, _stop.Token); } catch { return; }
        }
    }

    private async Task Talk()
    {
        using var ws = new ClientWebSocket(); using (var hurry = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token)) { hurry.CancelAfter(3000); await ws.ConnectAsync(new Uri($"ws://127.0.0.1:{_c.Obs.Port}"), hurry.Token); }
        _ws = ws;
        while (_c.Obs.On && await Receive(ws) is { } m)
        {
            var d = m["d"]!;
            switch ((int)m["op"]!)
            {
                case 0:                                                            // hello, perhaps asking for the password
                    var me = new JsonObject { ["rpcVersion"] = 1, ["eventSubscriptions"] = 1 | 4 | 8 | 64 };
                    if (d["authentication"] is { } a) me["authentication"] = Proof(Secret.Open(_c.Obs.Secret), (string)a["salt"]!, (string)a["challenge"]!);
                    await Send(ws, 1, me); break;
                case 2:
                    Connected = true; Status = "Conectado"; Log.Write("[OBS] conectado");
                    foreach (string q in new[] { "GetSceneList", "GetInputList", "GetRecordStatus", "GetStreamStatus" }) await Ask(q); break;
                case 5:
                    switch ((string)d["eventType"]!)
                    {
                        case "RecordStateChanged": Recording = (bool)d["eventData"]!["outputActive"]!; break;
                        case "StreamStateChanged": Streaming = (bool)d["eventData"]!["outputActive"]!; break;
                        case "SceneListChanged": await Ask("GetSceneList"); break;
                        case "InputCreated": case "InputRemoved": await Ask("GetInputList"); break;
                    }
                    break;
                case 7:
                    if (d["requestStatus"]?["result"] is { } r && !(bool)r) { Log.Write($"[OBS] {d["requestType"]}: {d["requestStatus"]?["comment"]}"); break; }
                    var o = d["responseData"]; if (o is null) break;
                    switch ((string)d["requestType"]!)
                    {
                        case "GetSceneList": Scenes = Names(o["scenes"], "sceneName", true); break;
                        case "GetInputList": Inputs = Names(o["inputs"], "inputName", false); break;
                        case "GetRecordStatus": Recording = (bool)o["outputActive"]!; break;
                        case "GetStreamStatus": Streaming = (bool)o["outputActive"]!; break;
                    }
                    break;
            }
        }
        if ((int?)ws.CloseStatus == 4009) throw new UnauthorizedAccessException();
    }

    private static string[] Names(JsonNode? list, string key, bool backwards) { var l = new List<string>(); if (list is JsonArray a) foreach (var x in a) l.Add((string)x![key]!); if (backwards) l.Reverse(); return l.ToArray(); }

    /// <summary>What OBS expects instead of the password itself.</summary>
    internal static string Proof(string password, string salt, string challenge)
    {
        static string H(string s) => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
        return H(H(password + salt) + challenge);
    }

    private async Task<JsonNode?> Receive(ClientWebSocket ws)
    {
        var all = new MemoryStream(); var b = new byte[16384];
        while (true)
        {
            var r = await ws.ReceiveAsync(b, _stop.Token); if (r.MessageType == WebSocketMessageType.Close) return null;
            all.Write(b, 0, r.Count); if (r.EndOfMessage) return JsonNode.Parse(all.ToArray());
            if (all.Length > 20_000_000) throw new IOException();
        }
    }

    private async Task Send(ClientWebSocket ws, int op, JsonObject d)
    {
        await _send.WaitAsync(_stop.Token);
        try { await ws.SendAsync(Encoding.UTF8.GetBytes(new JsonObject { ["op"] = op, ["d"] = d }.ToJsonString()), WebSocketMessageType.Text, true, _stop.Token); } finally { _send.Release(); }
    }

    private Task Ask(string what, JsonObject? with = null)
    {
        if (_ws is not { State: WebSocketState.Open } ws) { Log.Write("[OBS] sin conexión: " + what); return Task.CompletedTask; }
        var d = new JsonObject { ["requestType"] = what, ["requestId"] = Interlocked.Increment(ref _n).ToString() }; if (with is not null) d["requestData"] = with;
        return Send(ws, 6, d);
    }

    /// <summary>One of <see cref="Orders"/>, or "escena:Name" / "fuente:Name" (mutes that source).</summary>
    public void Do(string order) => _ = Task.Run(async () =>
    {
        try
        {
            if (order.StartsWith("escena:")) await Ask("SetCurrentProgramScene", new JsonObject { ["sceneName"] = order[7..] });
            else if (order.StartsWith("fuente:")) await Ask("ToggleInputMute", new JsonObject { ["inputName"] = order[7..] });
            else await Ask(order);
        }
        catch (Exception ex) { Log.Write("[OBS] " + ex.Message); }
    });

    public void Dispose() => _stop.Cancel();
}
