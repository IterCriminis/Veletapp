using System;
using System.Collections.Generic;

namespace Veletapp.Lighting;

/// <summary>Ambilight tuning, part of the settings file.</summary>
internal sealed class AmbilightConfig
{
    /// <summary>Screen grabs per second. The keys are animated at 30 fps regardless.</summary>
    public int CaptureFps { get; set; } = 20;
    public AmbilightLook Default { get; set; } = new();
    public List<AmbilightGame> Games { get; set; } = new();

    public AmbilightGame? GameFor(string? process) => string.IsNullOrEmpty(process) ? null
        : Games.Find(g => string.Equals(g.Process?.Trim(), process, StringComparison.OrdinalIgnoreCase));

    /// <summary>Repairs what a hand-edited settings file may contain.</summary>
    public void Fix()
    {
        Default ??= new AmbilightLook();
        Games ??= new List<AmbilightGame>();
        Games.RemoveAll(g => g is null);
        foreach (var g in Games) { g.Look ??= new AmbilightLook(); g.Highlight ??= new(); }
        CaptureFps = Math.Clamp(CaptureFps, 5, 60);
    }
}

/// <summary>How a picture is turned into key colours.</summary>
internal sealed class AmbilightLook
{
    /// <summary>1 = as on screen; higher = more vivid.</summary>
    public double Saturation { get; set; } = 2.6;
    /// <summary>Lifts mid tones (1 = physically linear, 2.2 = as encoded on screen).</summary>
    public double Gamma { get; set; } = 1.7;
    /// <summary>Dark scenes are brightened up to this many times (1 = never).</summary>
    public double MaxAutoGain { get; set; } = 4;
    /// <summary>Strips of the picture to ignore (HUD), as fractions of its size.</summary>
    public double CropTop { get; set; }
    public double CropBottom { get; set; }
    public double CropLeft { get; set; }
    public double CropRight { get; set; }
}

/// <summary>Look used while one game is in the foreground, plus keys held at a fixed colour.</summary>
internal sealed class AmbilightGame
{
    /// <summary>Process name without ".exe", as in Task Manager's Details tab.</summary>
    public string? Process { get; set; }
    public AmbilightLook Look { get; set; } = new();
    /// <summary>Key name ("1", "Q", "Space", "F5", "Shift"...) to "#RRGGBB".</summary>
    public Dictionary<string, string> Highlight { get; set; } = new();

    /// <summary>Diablo IV with its default controls: skills, potion and evade.</summary>
    public static AmbilightGame Diablo4() => new()
    {
        Process = "Diablo IV",
        Look = new AmbilightLook { Saturation = 3.0, Gamma = 1.7, MaxAutoGain = 3.0, CropBottom = 0.16 },
        Highlight = new()
        {
            ["1"] = "#FFA020", ["2"] = "#FFA020", ["3"] = "#FFA020", ["4"] = "#FFA020", ["Q"] = "#FF0010", ["Space"] = "#2060FF",
        },
    };

    public IEnumerable<(int Vk, int Rgb)> HighlightKeys()
    {
        foreach (var (key, color) in Highlight)
            if (VkOf(key) is int vk && Rgb.TryParse(color, out int rgb)) yield return (vk, rgb);
    }

    internal static int? VkOf(string? name)
    {
        string k = (name ?? "").Trim().ToUpperInvariant();
        if (k.Length == 1 && (k[0] is >= 'A' and <= 'Z' or >= '0' and <= '9')) return k[0];
        if (k.Length is 2 or 3 && k[0] == 'F' && int.TryParse(k.AsSpan(1), out int f) && f is >= 1 and <= 12) return 111 + f;
        return k switch
        {
            "SPACE" => 32, "TAB" => 9, "ESC" => 27, "ENTER" => 13, "CAPS" => 20, "BACKSPACE" => 8,
            "SHIFT" => 160, "CTRL" => 162, "ALT" => 164,
            "LEFT" => 37, "UP" => 38, "RIGHT" => 39, "DOWN" => 40,
            _ => null,
        };
    }
}
