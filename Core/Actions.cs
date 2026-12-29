using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Veletapp.Core;

/// <summary>Carries out what a key was told to do.</summary>
internal sealed class ActionRunner
{
    private readonly Action<KeyAction> _internal; private int _macro;

    /// <param name="own">Handles the actions about Veletapp itself (effect, profile, brightness).</param>
    public ActionRunner(Action<KeyAction> own) => _internal = own;

    public static readonly (string Id, string Name, int Vk)[] Media =
    {
        ("play", "Reproducir / pausa", 0xB3), ("next", "Siguiente", 0xB0), ("prev", "Anterior", 0xB1), ("stop", "Detener", 0xB2),
        ("mute", "Silenciar", 0xAD), ("volup", "Subir volumen", 0xAF), ("voldown", "Bajar volumen", 0xAE),
        ("calc", "Calculadora", 0xB7),
    };

    public void Run(KeyAction a) => Task.Run(() =>
    {
        try
        {
            switch (a.Kind)
            {
                case ActionKind.Bloquear: break;
                case ActionKind.Abrir: Open(a.Value); break;
                case ActionKind.Atajo: Shortcut(a.Value); break;
                case ActionKind.Texto: Type(a.Value); break;
                case ActionKind.Multimedia: foreach (var m in Media.Where(m => m.Id == a.Value)) Tap(m.Vk); break;
                case ActionKind.Macro: Play(a.Steps); break;
                case ActionKind.Script: Scripts.Run(a.Value); break;
                case ActionKind.Spotify: Scripts.ToSpotify(a.Value); break;
                case ActionKind.Discord: foreach (var d in Scripts.Discord.Where(d => d.Id == a.Value)) Shortcut(d.Key); break;
                case ActionKind.Salida: if (a.Value == "") Audio.UseNext(); else if (!Audio.Use(a.Value)) Log.Write("[Audio] no encuentro la salida " + a.Value); break;
                case ActionKind.Microfono: Audio.SetMicMuted(!(Audio.MicMuted() ?? false)); break;
                case ActionKind.VolumenApp: { var p = a.Value.Split('|'); if (p.Length == 2 && !Audio.Program(p[1], p[0])) Log.Write("[Audio] no suena nada en " + p[1]); break; }
                case ActionKind.Sistema: System_(a.Value); break;
                default: _internal(a); break;
            }
        }
        catch (Exception ex) { Log.Write($"[Acción] {a.Kind} «{a.Value}»: {ex.Message}"); }
    });

    public static readonly (string Id, string Name)[] Commands =
    {
        ("apagar", "Apagar el PC"), ("reiniciar", "Reiniciar el PC"), ("suspender", "Suspender el PC"), ("hibernar", "Hibernar el PC"), ("sesion", "Cerrar la sesión"), ("bloquear", "Bloquear el PC"), ("pantalla", "Apagar la pantalla"), ("escritorio", "Mostrar el escritorio"), ("tareas", "Administrador de tareas"),
        ("recorte", "Recortar la pantalla"), ("explorador", "Explorador de archivos"), ("microfono", "Silenciar el micrófono (Windows)"),
    };

    private static void System_(string what)
    {
        switch (what)
        {
            case "bloquear": LockWorkStation(); break;
            // Without a wait it isn't forced: a program with unsaved work can still ask.
            case "apagar": Shutdown("/s /t 0"); break;
            case "reiniciar": Shutdown("/r /t 0"); break;
            case "sesion": Shutdown("/l"); break;
            case "hibernar": if (!SetSuspendState(true, false, false)) Log.Write("[Acción] Windows no puede hibernar: la hibernación está desactivada"); break;
            case "suspender": SetSuspendState(false, false, false); break;
            case "pantalla": Thread.Sleep(400); SendMessageTimeoutW(new IntPtr(0xFFFF), 0x112, new IntPtr(0xF170), new IntPtr(2), 2, 500, out _); break;
            case "escritorio": Shortcut("Win+D"); break;
            case "tareas": Shortcut("Ctrl+Mayús+Esc"); break;
            case "recorte": Shortcut("Win+Mayús+S"); break;
            case "explorador": Shortcut("Win+E"); break;
            case "microfono": Shortcut("Win+Alt+K"); break;
        }
    }
    private static void Shutdown(string how)
    {
        Log.Write("[Acción] shutdown " + how);
        using var _ = Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, "shutdown.exe"), how) { UseShellExecute = false, CreateNoWindow = true });
    }
    [DllImport("user32.dll")] private static extern bool LockWorkStation();
    [DllImport("powrprof.dll")] private static extern bool SetSuspendState(bool hibernate, bool force, bool noWake);
    [DllImport("user32.dll")] private static extern IntPtr SendMessageTimeoutW(IntPtr h, int m, IntPtr w, IntPtr l, int f, int ms, out IntPtr r);

    private static void Open(string what)
    {
        what = what.Trim();
        if (what.Length == 0) return;
        // Accepts   "C:\ruta con espacios\x.exe" argumentos   as well as a bare path or web address.
        string file = what, args = "";
        if (what[0] == '"' && what.IndexOf('"', 1) is > 1 and int q) { file = what[1..q]; args = what[(q + 1)..].Trim(); }
        using var _ = Process.Start(new ProcessStartInfo(Environment.ExpandEnvironmentVariables(file), args) { UseShellExecute = true });
    }

    // ---- shortcuts -------------------------------------------------------------------------

    private static readonly Dictionary<string, int> Names = BuildNames();
    private static Dictionary<string, int> BuildNames()
    {
        var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["Ctrl"] = 0xA2, ["Mayús"] = 0xA0, ["Alt"] = 0xA4, ["AltGr"] = 0xA5, ["Win"] = 0x5B, ["Espacio"] = 0x20, ["Intro"] = 0x0D, ["Esc"] = 0x1B,
            ["Tab"] = 0x09, ["Retroceso"] = 0x08, ["Supr"] = 0x2E, ["Insertar"] = 0x2D, ["Inicio"] = 0x24, ["Fin"] = 0x23, ["RePág"] = 0x21, ["AvPág"] = 0x22,
            ["Izquierda"] = 0x25, ["Arriba"] = 0x26, ["Derecha"] = 0x27, ["Abajo"] = 0x28, ["ImprPant"] = 0x2C, ["Pausa"] = 0x13,
            ["Más"] = 0xBB, ["Menos"] = 0xBD, ["Coma"] = 0xBC, ["Punto"] = 0xBE,
            // The same in English; a key's own name is the first one above.
            ["Shift"] = 0xA0, ["Space"] = 0x20, ["Enter"] = 0x0D, ["Backspace"] = 0x08, ["Del"] = 0x2E, ["Delete"] = 0x2E, ["Insert"] = 0x2D, ["Home"] = 0x24, ["End"] = 0x23, ["PgUp"] = 0x21, ["PgDn"] = 0x22,
            ["Left"] = 0x25, ["Up"] = 0x26, ["Right"] = 0x27, ["Down"] = 0x28, ["PrtScn"] = 0x2C, ["Pause"] = 0x13, ["Plus"] = 0xBB, ["Minus"] = 0xBD, ["Comma"] = 0xBC, ["Period"] = 0xBE,
        };
        for (int c = 'A'; c <= 'Z'; c++) d[((char)c).ToString()] = c;
        for (int c = '0'; c <= '9'; c++) { d[((char)c).ToString()] = c; d["Num" + (char)c] = 0x60 + c - '0'; }
        for (int f = 1; f <= 24; f++) d["F" + f] = 0x6F + f;
        return d;
    }

    public static string? NameOfVk(int vk) => vk switch
    {
        0x10 or 0xA0 or 0xA1 when L.Now != "es" => "Shift", 0x10 or 0xA1 => "Mayús", 0x11 or 0xA3 => "Ctrl", 0x12 => "Alt", 0x5C => "Win",
        _ => (L.Now == "es" ? Names.FirstOrDefault(n => n.Value == vk) : Names.LastOrDefault(n => n.Value == vk)).Key,
    };

    /// <summary>"Ctrl+Mayús+S" to key codes, or null when some part isn't a key.</summary>
    internal static int[]? ParseShortcut(string s)
    {
        var parts = s.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return null;
        var r = new int[parts.Length];
        for (int i = 0; i < r.Length; i++) if (!Names.TryGetValue(parts[i], out r[i])) return null;
        return r;
    }

    private static void Shortcut(string s)
    {
        if (ParseShortcut(s) is not { } keys) { Log.Write("[Acción] atajo no válido: " + s); return; }
        foreach (int k in keys) { Press(k, true); Thread.Sleep(8); }
        foreach (int k in keys.Reverse()) Press(k, false);
    }

    /// <summary>For "push to talk": pressed as long as the key is.</summary>
    public static void Hold(string key, bool down) { if (ParseShortcut(key) is { Length: 1 } k) Press(k[0], down); }

    private static void Tap(int vk) { Press(vk, true); Press(vk, false); }

    private void Play(List<MacroStep> steps)
    {
        if (Interlocked.Exchange(ref _macro, 1) != 0) return;          // one at a time
        var held = new HashSet<int>();
        try
        {
            foreach (var s in steps)
            {
                if (s.DelayMs > 0) Thread.Sleep(Math.Min(s.DelayMs, 10000));
                Press(s.Key, s.Down);
                if (s.Down) held.Add(s.Key); else held.Remove(s.Key);
            }
        }
        finally { foreach (int k in held) Press(k, false); Volatile.Write(ref _macro, 0); }
    }

    // ---- synthetic input -------------------------------------------------------------------

    private static void Press(int vk, bool down)
    {
        // Games read scan codes, ordinary programs the virtual key: send both.
        uint scan = MapVirtualKeyW((uint)vk, 4);                        // may carry an E0 prefix in the high byte
        uint flags = (down ? 0u : 2u) | ((scan & 0xFF00) != 0 || vk is 0x5B or 0x5C or 0xA3 or 0xA5 or (>= 0x21 and <= 0x2E) or (>= 0xAD and <= 0xB7) ? 1u : 0u);
        Send(new Input { Type = 1, Vk = (ushort)vk, Scan = (ushort)(scan & 0xFF), Flags = flags });
    }

    private static void Type(string text)
    {
        foreach (char c in text.Replace("\r\n", "\n"))
        {
            if (c == '\n') { Tap(0x0D); continue; }
            Send(new Input { Type = 1, Scan = c, Flags = 4 }, new Input { Type = 1, Scan = c, Flags = 6 });
            Thread.Sleep(2);
        }
    }

    private static void Send(params Input[] i)
    {
        if (SendInput((uint)i.Length, i, Marshal.SizeOf<Input>()) != i.Length) Log.Write("[Acción] Windows ha rechazado la pulsación (¿programa de administrador delante?)");
    }

    /// <summary>INPUT with its keyboard member, 64-bit layout (40 bytes).</summary>
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    internal struct Input
    {
        [FieldOffset(0)] public int Type; [FieldOffset(8)] public ushort Vk; [FieldOffset(10)] public ushort Scan; [FieldOffset(12)] public uint Flags;
    }
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint n, Input[] i, int size);
    [DllImport("user32.dll")] private static extern uint MapVirtualKeyW(uint code, uint kind);
}
