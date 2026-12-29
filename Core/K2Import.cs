using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using Veletapp.Keyboard;

namespace Veletapp.Core;

/// <summary>Reads a database with the SQLite that comes with Windows.</summary>
internal sealed class Sqlite : IDisposable
{
    private const string Dll = "winsqlite3"; private nint _db;
    public Sqlite(string file) { if (sqlite3_open_v2(file, out _db, 1, null) != 0) { Dispose(); throw new IOException("no se puede abrir " + Path.GetFileName(file)); } sqlite3_busy_timeout(_db, 2000); }
    public List<string?[]> Rows(string sql)
    {
        if (sqlite3_prepare_v2(_db, sql, -1, out nint s, 0) != 0) throw new IOException("base de datos con otro formato");
        var all = new List<string?[]>();
        try { while (sqlite3_step(s) == 100) { var r = new string?[sqlite3_column_count(s)]; for (int i = 0; i < r.Length; i++) r[i] = Marshal.PtrToStringUTF8(sqlite3_column_text(s, i)); all.Add(r); } } finally { sqlite3_finalize(s); }
        return all;
    }
    public void Dispose() { if (_db != 0) sqlite3_close_v2(_db); _db = 0; }
    [DllImport(Dll)] private static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string f, out nint db, int flags, string? vfs);
    [DllImport(Dll)] private static extern int sqlite3_busy_timeout(nint db, int ms);
    [DllImport(Dll)] private static extern int sqlite3_prepare_v2(nint db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int n, out nint s, nint tail);
    [DllImport(Dll)] private static extern int sqlite3_step(nint s);
    [DllImport(Dll)] private static extern int sqlite3_column_count(nint s);
    [DllImport(Dll)] private static extern nint sqlite3_column_text(nint s, int i);
    [DllImport(Dll)] private static extern int sqlite3_finalize(nint s);
    [DllImport(Dll)] private static extern int sqlite3_close_v2(nint db);
}

/// <summary>Brings the keys and macros of K2's Everest profiles over as new profiles. K2 itself had
/// imported Base Camp's, so those come along.</summary>
internal static class K2Import
{
    public static string DefaultFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "K2", "K2.App", "everest.db");

    public sealed record Result(List<Profile> Profiles, List<string> Skipped);

    public static Result Read(string file)
    {
        using var db = new Sqlite(file); var skipped = new List<string>(); var macros = new Dictionary<string, List<MacroStep>>();
        try { foreach (var r in db.Rows("SELECT Id, Name, InputsJson FROM Macros")) { var m = Macro(r[2]); macros[r[0]!] = m; if (r[1] is { Length: > 0 } n) macros.TryAdd(n, m); } } catch (IOException) { }
        var names = new Dictionary<string, string>(); try { foreach (var r in db.Rows("SELECT Key, Value FROM Settings WHERE Key LIKE 'profile.%.name'")) names[r[0]!.Split('.')[1]] = r[1] ?? ""; } catch (IOException) { }
        var all = new SortedDictionary<int, Profile>();
        foreach (var r in db.Rows("SELECT Profile, KeyMatrix, ActionType, ActionValue FROM Keys WHERE ActionType IS NOT NULL AND ActionType <> ''"))
        {
            int slot = int.Parse(r[0]!), id = int.Parse(r[1]!); if (r[2] is "none" or "bc:Default") continue;
            var a = Translate(r[2]!, r[3] ?? "", macros);
            if (a is null || KeyMap.Find(id) is not { Remap: > 0 }) { skipped.Add($"{KeyMap.NameOf(id)} ({r[2]})"); continue; }
            if (!all.TryGetValue(slot, out var p)) all[slot] = p = new Profile { Name = "K2: " + (names.GetValueOrDefault(r[0]!) is { Length: > 0 } n ? n : "perfil " + slot) };
            p.Keys[id] = a;
        }
        return new(all.Values.ToList(), skipped);
    }

    internal static KeyAction? Translate(string type, string v, Dictionary<string, List<MacroStep>> macros)
    {
        static KeyAction A(ActionKind k, string v) => new() { Kind = k, Value = v };
        switch (type)
        {
            case "url": return A(ActionKind.Abrir, v.Contains("://") ? v : "https://" + v);
            case "exec": return A(ActionKind.Abrir, $"\"{v.Replace("|console", "")}\"");
            case "folder": return A(ActionKind.Abrir, $"\"{v}\"");
            case "command": return A(ActionKind.Script, v);
            case "keys": case "adobe": case "davinci": case "zoom": return Shortcut(v) is { } s ? A(ActionKind.Atajo, s) : null;
            case "text": return v.StartsWith('{') ? null : A(ActionKind.Texto, v);
            case "emoji": return A(ActionKind.Texto, v);
            case "disable": return A(ActionKind.Bloquear, "");
            case "macro": return macros.TryGetValue(v, out var m) && m.Count > 0 ? new KeyAction { Kind = ActionKind.Macro, Steps = m } : null;
            case "media":
                string? id = v.ToLowerInvariant().Replace(" ", "").Replace("/", "").Replace("-", "").Replace("_", "") switch { "playpause" => "play", "next" or "nexttrack" => "next", "previous" or "previoustrack" or "prev" => "prev", "stop" => "stop", "mute" or "volumemute" => "mute", "volumeup" or "volup" => "volup", "volumedown" or "voldown" => "voldown", _ => null };
                return id is null ? null : A(ActionKind.Multimedia, id);
            case "oscmd":
                return v.ToLowerInvariant() switch { "lock computer" or "lock" => A(ActionKind.Sistema, "bloquear"), "sleep" => A(ActionKind.Sistema, "suspender"), "shutdown" or "shut down" => A(ActionKind.Sistema, "apagar"), "restart" or "reboot" => A(ActionKind.Sistema, "reiniciar"), "task manager" or "taskmgr" or "run task manager" => A(ActionKind.Sistema, "tareas"), "explorer" or "run explorer" => A(ActionKind.Sistema, "explorador"), "calculator" or "calc" => A(ActionKind.Multimedia, "calc"), _ => null };
            default: return null;
        }
    }

    internal static string? Shortcut(string v)
    {
        var o = new List<string>();
        foreach (string raw in v.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            o.Add(raw.ToUpperInvariant() switch
            {
                "CTRL" or "CONTROL" => "Ctrl", "SHIFT" => "Mayús", "ALT" => "Alt", "WIN" or "META" or "CMD" or "GUI" => "Win", "ENTER" or "RETURN" => "Intro", "ESC" or "ESCAPE" => "Esc", "TAB" => "Tab", "BACKSPACE" or "BS" => "Retroceso", "DELETE" or "DEL" => "Supr", "INSERT" or "INS" => "Insertar",
                "HOME" => "Inicio", "END" => "Fin", "PAGEUP" or "PGUP" => "RePág", "PAGEDOWN" or "PGDN" => "AvPág", "UP" or "ARROWUP" => "Arriba", "DOWN" or "ARROWDOWN" => "Abajo", "LEFT" or "ARROWLEFT" => "Izquierda", "RIGHT" or "ARROWRIGHT" => "Derecha", "SPACE" => "Espacio", "PRTSC" => "ImprPant", "PAUSE" => "Pausa", "MINUS" => "Menos",
                var k when k.StartsWith("NUMPAD") && k.Length == 7 => "Num" + k[6], var k => k,
            });
        string s = string.Join("+", o); return ActionRunner.ParseShortcut(s) is null ? null : s;
    }

    private static List<MacroStep> Macro(string? json)
    {
        var l = new List<MacroStep>(); if (string.IsNullOrEmpty(json)) return l;
        try
        {
            // K2 notes the pause after each step; here it goes before.
            using var d = JsonDocument.Parse(json); int wait = 0;
            foreach (var e in d.RootElement.EnumerateArray())
            {
                string t = e.TryGetProperty("type", out var x) ? x.GetString() ?? "" : ""; int delay = e.TryGetProperty("delay", out x) && x.TryGetInt32(out int n) ? n : 0, key = e.TryGetProperty("key", out x) && x.TryGetInt32(out n) ? n : 0;
                if (t is "keydown" or "keyup" && key is > 0 and < 255) { l.Add(new MacroStep { Key = key, Down = t == "keydown", DelayMs = wait }); wait = delay; } else wait += delay;
            }
        }
        catch (JsonException) { l.Clear(); }
        return l;
    }
}
