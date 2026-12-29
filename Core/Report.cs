using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Veletapp.Core;

/// <summary>What someone needs to help with a problem, without anything about the person.</summary>
internal static class Report
{
    /// <summary>Where the program is published, "owner/name"; empty until it is.</summary>
    public static readonly string Repo = "IterCriminis/Veletapp";

    public static string Build(Controller c)
    {
        var s = new StringBuilder($"Veletapp {typeof(Report).Assembly.GetName().Version?.ToString(3)}, {Environment.OSVersion.VersionString}\n");
        s.Append("Everest: ").Append(c.Connected ? "conectado" : c.Config.HadEverest ? "sin conectar" : "no tiene").Append('\n');
        foreach (var g in c.Devices.Gadgets) s.Append($"{g.Maker}: {g.Name}, {g.Kind}, luces {g.Lights}\n");
        string log = ""; try { log = File.ReadAllText(Path.Combine(Paths.Data, "veletapp.log")); } catch { }
        return s.Append('\n').Append(Clean(log, Environment.UserName)).ToString();
    }

    /// <summary>Leaves out the programs that were open, the names people give to their devices and the user's own.</summary>
    internal static string Clean(string log, string user)
    {
        var lines = log.Split('\n').Where(l => !l.Contains("following:")).Select(l =>
        {
            if (l.Contains("Bluetooth") || l.Contains("[Lámparas]")) l = Regex.Replace(l, "«[^»]*»", "«…»");
            if (l.Contains("[Sonido]")) l = Regex.Replace(l, @"\(Por [^)]*\)", "(por el programa)");
            l = Regex.Replace(l, @"(?i)([a-z]:\\users\\)[^\\\s]+", "$1…"); l = Regex.Replace(l, @"\b\d{1,3}(\.\d{1,3}){3}\b", m => m.Value.EndsWith(".0") ? m.Value : "…");
            return user.Length > 2 ? l.Replace(user, "…", StringComparison.OrdinalIgnoreCase) : l;
        }).ToArray();
        return string.Join("\n", lines.Length <= 400 ? lines : lines[..100].Append("[…]").Concat(lines[^300..]));
    }
}
