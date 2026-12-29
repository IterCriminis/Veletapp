using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Veletapp.Core;

/// <summary>Runs the person's own scripts, and lets them (or anything else) order Veletapp about:
/// Veletapp.exe --orden efecto Fuego</summary>
internal static class Scripts
{
    /// <summary>Program and arguments for a script, by its extension.</summary>
    internal static (string File, string Args) Command(string what)
    {
        what = what.Trim(); string file = what, args = "";
        if (what.StartsWith('"') && what.IndexOf('"', 1) is > 1 and int q) { file = what[1..q]; args = what[(q + 1)..].Trim(); }
        string quoted = $"\"{file}\"" + (args == "" ? "" : " " + args);
        return Path.GetExtension(file).ToLowerInvariant() switch
        {
            ".ps1" => ("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File " + quoted), ".py" or ".pyw" => ("py.exe", quoted), ".js" => ("node.exe", quoted), ".vbs" => ("wscript.exe", quoted),
            ".bat" or ".cmd" => ("cmd.exe", $"/c \"{quoted}\""), _ => (file, args),
        };
    }

    public static void Run(string what)
    {
        var (file, args) = Command(what);
        var i = new ProcessStartInfo(file, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, StandardErrorEncoding = Encoding.UTF8 };
        i.Environment["VELETAPP"] = Environment.ProcessPath; string dir = Path.GetDirectoryName(Path.GetFullPath(what.Trim().Trim('"').Split('"')[0])) ?? ""; if (Directory.Exists(dir)) i.WorkingDirectory = dir;
        using var p = Process.Start(i)!; string bad = p.StandardError.ReadToEnd(); p.WaitForExit();
        if (p.ExitCode != 0) Log.Write($"[Script] {what} ha terminado con el código {p.ExitCode}. {bad.Trim()}");
    }

    private const string Door = "Veletapp-ordenes";

    /// <summary>Hands an order to the Veletapp that is already running.</summary>
    public static bool SendOrder(string order, string value, string door = Door)
    {
        try { using var c = new NamedPipeClientStream(".", door, PipeDirection.Out, PipeOptions.CurrentUserOnly); c.Connect(1500); var b = Encoding.UTF8.GetBytes(order + "\t" + value); c.Write(b, 0, b.Length); return true; }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException) { return false; }
    }

    public static void Listen(Action<string, string> order, CancellationToken stop, string door = Door) => new Thread(() =>
    {
        while (!stop.IsCancellationRequested)
            try
            {
                using var s = new NamedPipeServerStream(door, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
                s.WaitForConnectionAsync(stop).GetAwaiter().GetResult(); using var r = new StreamReader(s, Encoding.UTF8); var b = new char[600]; int n = r.ReadBlock(b, 0, b.Length);
                var p = new string(b, 0, n).Split('\t', 2); if (p.Length == 2) order(p[0], p[1]);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { Log.Write("[Órdenes] " + ex.Message); if (stop.WaitHandle.WaitOne(2000)) return; }
    }) { IsBackground = true, Name = "Veletapp órdenes" }.Start();

    // ---- Spotify, without an account: what its own window accepts -----------------------------

    public static readonly (string Id, string Name)[] Spotify = { ("play", "Reproducir / pausa"), ("next", "Siguiente"), ("prev", "Anterior"), ("+", "Subir su volumen"), ("-", "Bajar su volumen"), ("mute", "Silenciarlo"), ("abrir", "Abrirlo o mostrarlo") };

    public static void ToSpotify(string what)
    {
        if (what is "+" or "-" or "mute") { if (!Audio.Program("Spotify", what)) Log.Write("[Spotify] no está sonando"); return; }
        if (what == "abrir" || what.StartsWith("spotify:")) { using var _ = Process.Start(new ProcessStartInfo(what == "abrir" ? "spotify:" : what) { UseShellExecute = true }); return; }
        int cmd = what switch { "next" => 11, "prev" => 12, _ => 14 };
        foreach (var p in Process.GetProcessesByName("Spotify")) using (p) if (p.MainWindowHandle != 0) { SendMessageTimeoutW(p.MainWindowHandle, 0x319, 0, cmd << 16, 2, 500, out _); return; }
        Log.Write("[Spotify] no está abierto");
    }
    /// <summary>"Artist - Song" while it plays; its window's title says so.</summary>
    public static string? NowPlaying() { foreach (var p in Process.GetProcessesByName("Spotify")) using (p) if (p.MainWindowTitle is { Length: > 0 } t && t.Contains(" - ")) return t; return null; }
    [DllImport("user32.dll")] private static extern nint SendMessageTimeoutW(nint h, int m, nint w, nint l, int f, int ms, out nint r);

    // ---- Discord: keys that no keyboard has, to be recorded once in its settings ----------------

    public static readonly (string Id, string Name, string Key)[] Discord = { ("silenciar", "Silenciar el micrófono", "F13"), ("ensordecer", "Ensordecer", "F14"), ("hablar", "Pulsar para hablar", "F15"), ("salir", "Desconectarse", "F16"), ("compartir", "Compartir pantalla", "F17"), ("superposicion", "Superposición", "F18") };
}
