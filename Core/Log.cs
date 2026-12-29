using System;
using System.IO;

namespace Veletapp.Core;

/// <summary>Where Veletapp keeps its files: a "datos" folder next to the program when that is
/// writable (portable use), the user's local application data otherwise.</summary>
internal static class Paths
{
    public static readonly string Data = Pick();

    private static string Pick()
    {
        string near = Path.Combine(AppContext.BaseDirectory, "datos");
        try
        {
            Directory.CreateDirectory(near);
            string probe = Path.Combine(near, ".prueba");
            File.WriteAllText(probe, ""); File.Delete(probe);
            return near;
        }
        catch
        {
            string far = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Veletapp");
            Directory.CreateDirectory(far);
            return far;
        }
    }
}

internal static class Log
{
    private static readonly object Gate = new();
    private static readonly string File_ = Path.Combine(Paths.Data, "veletapp.log");
    private static int _lines;

    public static void Start()
    {
        lock (Gate)
            try { File.WriteAllText(File_, $"Veletapp {typeof(Log).Assembly.GetName().Version} - {DateTime.Now:yyyy-MM-dd HH:mm:ss} - {Environment.OSVersion}\n"); } catch { }
    }

    public static void Write(string s)
    {
        lock (Gate)
        {
            if (++_lines > 20000) return;           // a fault repeating forever must not fill the disk
            try { File.AppendAllText(File_, $"{DateTime.Now:HH:mm:ss.fff} {s}\n"); } catch { }
        }
    }
}
