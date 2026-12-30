using System;
using System.Collections.Generic;

namespace Veletapp.Lighting;

/// <summary>Ambilight tuning, part of the settings file.</summary>
internal sealed class AmbilightConfig
{
    /// <summary>Screen grabs per second. The keys are animated at 30 fps regardless.</summary>
    public int CaptureFps { get; set; } = 20;
    public AmbilightLook Default { get; set; } = new();
    /// <summary>In known games, their keys stay at a fixed colour while the rest follow the screen.</summary>
    public bool FixedKeys { get; set; }
    /// <summary>Lights with the pace and the darkness that suit each kind of game.</summary>
    public bool ByKind { get; set; } = true;
    public Mood MoodFor(string? process) => ByKind && GameFor(process) is null ? Mood.Of(Sound.SoundPresets.ForProgram(process)) : Mood.Usual;
    public List<AmbilightGame> Games { get; set; } = new();

    public AmbilightGame? GameFor(string? process) => string.IsNullOrEmpty(process) ? null
        : Games.Find(g => string.Equals(g.Process?.Trim(), process, StringComparison.OrdinalIgnoreCase));

    /// <summary>The keys that don't follow the screen: those written by hand in the settings file, or the game's own.</summary>
    public IEnumerable<(int Vk, int Rgb)> FixedFor(string? process) => !FixedKeys ? Array.Empty<(int, int)>()
        : GameFor(process) is { Highlight.Count: > 0 } g ? g.HighlightKeys() : Core.Genres.KeysOf(process);

    /// <summary>Repairs what a hand-edited settings file may contain.</summary>
    public void Fix()
    {
        Default ??= new AmbilightLook();
        Games ??= new List<AmbilightGame>();
        Games.RemoveAll(g => g is null);
        foreach (var g in Games) { g.Look ??= new AmbilightLook(); g.Highlight ??= new(); }
        // Until 1.1 Diablo IV came with these, and nothing in the program to take them off.
        foreach (var g in Games) if (g.Highlight.Count == 6 && g.Highlight.GetValueOrDefault("Q") == "#FF0010" && g.Highlight.GetValueOrDefault("1") == "#FFA020" && g.Highlight.GetValueOrDefault("Space") == "#2060FF") g.Highlight.Clear();
        CaptureFps = Math.Clamp(CaptureFps, 5, 60);
    }
}

/// <summary>What a kind of game asks of the lights, over the person's own settings.</summary>
/// <param name="Pace">Times the usual fade: less = snappier.</param>
/// <param name="Lift">The most a dark scene may be brightened, so that a horror game stays dark.</param>
/// <param name="Bottom">Strip of buttons and maps at the bottom that is not scenery, as a fraction.</param>
internal sealed record Mood(double Pace, double Lift, double Bottom)
{
    public static readonly Mood Usual = new(1, 99, 0);
    private static readonly Mood Quick = new(0.5, 99, 0), Calm = new(1.6, 99, 0), Dark = new(1.8, 2, 0);
    public static Mood Of(string? kind) => kind switch
    {
        "fps" or "royale" or "carreras" or "lucha" or "ritmo" => Quick, "fpsacc" or "accion" => Quick with { Pace = 0.7 },
        "terror" or "sigilo" => Dark, "rpg" or "aventura" or "cine" or "simulacion" or "superviv" => Calm,
        "arpg" => new(0.8, 3, 0.16), "moba" => new(0.8, 99, 0.2), "rts" => new(1.6, 99, 0.2), "mmo" => new(1.2, 99, 0.12), _ => Usual,
    };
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

    /// <summary>Diablo IV: the strip with its skills and globes is left out of the picture.</summary>
    public static AmbilightGame Diablo4() => new()
    {
        Process = "Diablo IV",
        Look = new AmbilightLook { Saturation = 3.0, Gamma = 1.7, MaxAutoGain = 3.0, CropBottom = 0.16 },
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
