using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Veletapp.Lighting;

namespace Veletapp.Core;

internal enum EffectKind { Ambilight, Musica, Ondas, Fuego, Lluvia, Ola, Respiracion, Fijo, EstadoPc, Apagado, Reactiva, Tornado, Pintado }
internal enum ColorKind { Uno, Dos, Arcoiris }
internal enum ActionKind { Bloquear, Abrir, Atajo, Texto, Multimedia, Macro, Efecto, Perfil, Brillo, Dpi, Sonido, Sistema, Obs, Spotify, Discord, Script, Salida, Microfono, VolumenApp }

internal sealed class LightSettings
{
    public EffectKind Effect { get; set; } = EffectKind.Ambilight;
    public int Speed { get; set; } = 60;
    public ColorKind Colors { get; set; } = ColorKind.Uno;
    public string Color1 { get; set; } = "#FF7A2F";
    public string Color2 { get; set; } = "#2447FF";
    /// <summary>Colour of each key, by id, for the painted effect.</summary>
    public Dictionary<int, string> Paint { get; set; } = new();
}

/// <summary>What the dial shows and does by itself.</summary>
/// <summary>A device seen before, so it still shows when it isn't here.</summary>
internal sealed class KnownBattery
{
    public string Name { get; set; } = ""; public string Kind { get; set; } = "Otro"; public int Percent { get; set; } public bool Rough { get; set; }
}

internal sealed class DialSettings
{
    /// <summary>Off until the person changes something: the keyboard keeps what it had.</summary>
    public bool Managed { get; set; }
    public int Menus { get; set; } = 255;
    public string Color { get; set; } = "#2EBE6E";
    public bool Saver { get; set; } = true;
    public string SaverShows { get; set; } = "reloj";
    public int SaverSeconds { get; set; } = 30;
    public bool Off { get; set; }
    public int OffSeconds { get; set; } = 600;
    public int Screens { get; set; } = 100;
    /// <summary>Files of the pictures stored in D1-D4 and the dial, to show them here.</summary>
    public string[] Pictures { get; set; } = new string[5];
}

/// <summary>The keys with a screen that some Corsair keyboards carry instead of the numpad.</summary>
internal sealed class DeckSettings
{
    public bool On { get; set; } = true;
    public int Brightness { get; set; } = 80;
    /// <summary>What the big screen shows: "pc", "reloj" or "imagen".</summary>
    public string Shows { get; set; } = "pc";
    /// <summary>Files of the pictures of the twelve keys and, last, the big screen.</summary>
    public string[] Pictures { get; set; } = new string[13];
    /// <summary>The one put in a Vanguard's screen.</summary>
    public string Vanguard { get; set; } = "";
}

internal sealed class SoundSettings
{
    public bool On { get; set; } = true;
    /// <summary>Empty: chosen by the program in front.</summary>
    public string Fixed { get; set; } = "";
    /// <summary>For programs nothing is known about.</summary>
    public string Usual { get; set; } = "musica";
    public bool Correct { get; set; } = true;
    public int Strength { get; set; } = 100;
    public double[] Bands { get; set; } = new double[10];
    /// <summary>"", "altavoces" (as if from speakers in front) or "amplio".</summary>
    public string Space { get; set; } = "";
    public string Mic { get; set; } = "";
    public int MicGain { get; set; }
    /// <summary>Windows' identifiers of the headset, kept for when it is off.</summary>
    public string OutId { get; set; } = "";
    /// <summary>Outputs the person has said are, or aren't, to be equalized. The rest are guessed.</summary>
    public Dictionary<string, bool> Outputs { get; set; } = new();
    public string MicId { get; set; } = "";
    /// <summary>The measured model chosen by hand for an output, by its name; "-" = none.</summary>
    public Dictionary<string, string> Models { get; set; } = new();
}

internal sealed class ObsSettings { public bool On { get; set; } public int Port { get; set; } = 4455; /* sealed by Windows for this user */ public string Secret { get; set; } = ""; }

internal sealed class MacroStep { public int Key { get; set; } public bool Down { get; set; } public int DelayMs { get; set; } }

internal sealed class KeyAction
{
    public ActionKind Kind { get; set; } = ActionKind.Abrir;
    public string Value { get; set; } = "";
    public List<MacroStep> Steps { get; set; } = new();
    /// <summary>What it does when kept down; null = the same as a tap.</summary>
    public KeyAction? Hold { get; set; }

    public KeyAction Copy() => new() { Kind = Kind, Value = Value, Steps = Steps.ToList(), Hold = Hold?.Copy() };
}

internal enum LightBrand { Hue, Xiaomi, Govee }
/// <summary>Where a lamp is, looking at the screen. "Todo": anywhere in the room; "Centro": behind the monitor.</summary>
internal enum LightZone { Todo, Izquierda, Centro, Derecha, Encima, Debajo, Tira }

/// <summary>A lamp of the house, and which part of the picture it follows.</summary>
internal sealed class SmartLight
{
    public LightBrand Brand { get; set; }
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Address { get; set; } = "";
    public LightZone Zone { get; set; }
    public bool On { get; set; }
    /// <summary>For a strip: where it begins and ends on the edge (see Rim), and which way it runs.</summary>
    public double From { get; set; } = 0.82; public double To { get; set; } = 0.5; public bool Reverse { get; set; }
    /// <summary>How many colours it can show at once; 0 = not known, taken as one.</summary>
    public int Parts { get; set; }
    /// <summary>The Hue bridge's newer name for it, needed to show several colours.</summary>
    public string Rid { get; set; } = "";
}

internal sealed class MouseSettings
{
    /// <summary>Off: the mouse keeps the settings stored in it.</summary>
    public bool Managed { get; set; }
    public int Dpi { get; set; } = 800;
    public int Rate { get; set; } = 1000;
    /// <summary>Another rate while a known game is in front; a profile's own still wins.</summary>
    public bool Faster { get; set; }
    public int GameRate { get; set; }
    public int RateFor(int profile, bool playing) => profile > 0 ? profile : Faster && playing && GameRate > 0 ? GameRate : Rate;
    /// <summary>The steps the DPI buttons go through.</summary>
    public List<int> Steps { get; set; } = new() { 800, 1600, 3200 };
    /// <summary>While a "precision" button is held.</summary>
    public int Precision { get; set; } = 400;
    /// <summary>Height at which it stops reading: 0 low, 1 medium, 2 high; -1 as it was.</summary>
    public int LiftOff { get; set; } = -1;
}

internal sealed class Profile
{
    public string Name { get; set; } = "General";
    /// <summary>Programs (without .exe) that switch this profile on while in front.</summary>
    public List<string> Programs { get; set; } = new();
    public LightSettings Light { get; set; } = new();
    public Dictionary<int, KeyAction> Keys { get; set; } = new();
    /// <summary>Jobs of the mouse's buttons, by <see cref="Devices.MouseButtons"/> number.</summary>
    public Dictionary<int, KeyAction> Buttons { get; set; } = new();
    /// <summary>Sound preset; empty = automatic.</summary>
    public string Sound { get; set; } = "";
    /// <summary>The mouse's sensitivity and rate in this profile; 0 = the usual ones.</summary>
    public int Dpi { get; set; }
    public int Rate { get; set; }
}

internal sealed class Config
{
    public int Brightness { get; set; } = 100;
    /// <summary>"" = the same as Windows.</summary>
    public string Language { get; set; } = "";
    /// <summary>May look things up: measurements of headphones and new firmware.</summary>
    public bool Online { get; set; } = true;
    public Dictionary<string, Devices.FirmwareRecord> Firmware { get; set; } = new();
    /// <summary>The drawing chosen by hand for a device, by its name.</summary>
    public Dictionary<string, string> Looks { get; set; } = new();
    /// <summary>The first-steps page has been seen.</summary>
    public bool Welcomed { get; set; }
    public DateTime UpdateChecked { get; set; } public string UpdateTold { get; set; } = "";
    /// <summary>Whose legends the keyboard has: "" = Windows' current layout. And its shape: 0 the usual there, 1 tall Enter, 2 lying Enter.</summary>
    public string Legends { get; set; } = ""; public int Shape { get; set; }
    /// <summary>What each third of the F row shows over any effect; "" = nothing.</summary>
    public string[] Bar { get; set; } = { "", "", "" };
    /// <summary>Lights that tell how the game is going, in those that say.</summary>
    public bool GameLights { get; set; } = true; public int GamePort { get; set; } = 47824; public int RocketPort { get; set; } = Rocket.Port; public int ThunderPort { get; set; } = 8111; public string GameKey { get; set; } = "";
    public bool PadOnRight { get; set; } = true;
    /// <summary>The keyboard says itself on which side the numpad is.</summary>
    public bool PadAuto { get; set; } = true;
    public bool AutoProfiles { get; set; } = true;
    /// <summary>The first profile is the general one: used when no other applies, and its keys
    /// work in every profile that doesn't define them itself.</summary>
    public List<Profile> Profiles { get; set; } = new();

    public int OffAfterMinutes { get; set; }
    public bool OffWithScreen { get; set; } = true;
    public bool GpuAlert { get; set; } = true;
    public int GpuAlertTemp { get; set; } = 83;

    public bool DigitalClock { get; set; } = true;
    public bool SyncClock { get; set; } = true;
    public bool Clock12 { get; set; }
    public bool StartHidden { get; set; }
    public bool Ring { get; set; } = true;
    public bool Indicators { get; set; } = true;
    /// <summary>Devices the person doesn't want next to the clock.</summary>
    /// <summary>A Mountain Everest has been connected some time: without one, its pages are left out.</summary>
    public bool HadEverest { get; set; }
    /// <summary>Lights of each Logitech or Corsair device: "seguir" or a colour. Missing = its own.</summary>
    public Dictionary<string, string> Gadgets { get; set; } = new();
    public List<KnownBattery> BatteryKnown { get; set; } = new();
    public List<string> BatteryHidden { get; set; } = new();
    /// <summary>Ask PlayStation controllers for their full messages over Bluetooth.</summary>
    public bool WakePads { get; set; }
    public DialSettings Dial { get; set; } = new();
    public DeckSettings Deck { get; set; } = new();
    public SoundSettings Sound { get; set; } = new();
    public ObsSettings Obs { get; set; } = new();
    /// <summary>Colour of the headset's logos; empty = the headset's own effect.</summary>
    public string HeadsetColor { get; set; } = "";

    public bool OpenRgb { get; set; }
    public string OpenRgbHost { get; set; } = "127.0.0.1";
    public int OpenRgbPort { get; set; } = 6742;
    public List<string> OpenRgbSkip { get; set; } = new();

    public MouseSettings Mouse { get; set; } = new();
    /// <summary>One icon per battery next to the clock.</summary>
    public bool BatteryIcons { get; set; } = true;
    public bool BatteryNumbers { get; set; } = true;
    public int LowBattery { get; set; } = 20;

    public bool SmartLightsOn { get; set; } = true;
    public List<SmartLight> Lights { get; set; } = new();
    public string HueBridge { get; set; } = "";
    public string HueKey { get; set; } = "";

    public bool StreamDeck { get; set; } = true;
    public int StreamDeckPort { get; set; } = 47823;
    /// <summary>Only a program that knows this may give orders. Made up on first use.</summary>
    public string StreamDeckKey { get; set; } = "";

    public AmbilightConfig Ambilight { get; set; } = new();

    /// <summary>Keys left silent in the keyboard, so that a crash can be cleaned up next time.</summary>
    public List<int> SilentKeys { get; set; } = new();

    [JsonIgnore] public Profile General => Profiles[0];

    // ---- file ------------------------------------------------------------------------------

    private static string FilePath => Path.Combine(Paths.Data, "ajustes.json");
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    public static Config Load()
    {
        try { if (File.Exists(FilePath)) return Parse(File.ReadAllText(FilePath)); }
        catch (Exception ex)
        {
            Log.Write("[Ajustes] archivo dañado, se guarda aparte y se empieza de cero: " + ex.Message);
            try { File.Copy(FilePath, FilePath + ".dañado", true); } catch { }
        }
        return Parse("{}");
    }

    internal static Config Parse(string text)
    {
        var c = JsonSerializer.Deserialize<Config>(text, Json) ?? new Config();
        bool fresh = c.Profiles is null || c.Profiles.Count == 0;
        c.Profiles ??= new(); c.OpenRgbSkip ??= new(); c.SilentKeys ??= new(); c.OpenRgbHost ??= "127.0.0.1";
        c.Profiles.RemoveAll(p => p is null);
        if (c.Profiles.Count == 0) c.Profiles.Add(new Profile());
        foreach (var p in c.Profiles)
        {
            p.Name ??= "Perfil"; p.Programs ??= new(); p.Light ??= new(); p.Light.Paint ??= new(); p.Keys ??= new(); p.Buttons ??= new(); p.Sound ??= "";
            foreach (var k in p.Keys.Where(k => k.Value is null).Select(k => k.Key).ToList()) p.Keys.Remove(k);
            foreach (var k in p.Buttons.Where(k => k.Value is null).Select(k => k.Key).ToList()) p.Buttons.Remove(k);
            foreach (var a in p.Keys.Values.Concat(p.Buttons.Values)) { a.Value ??= ""; a.Steps ??= new(); if (a.Hold is { } h) { h.Value ??= ""; h.Steps ??= new(); h.Hold = null; } }
        }
        c.Ambilight ??= new(); c.Ambilight.Fix(); c.Mouse ??= new(); c.Lights ??= new(); c.Lights.RemoveAll(l => l is null || string.IsNullOrEmpty(l.Address) || string.IsNullOrEmpty(l.Id));
        c.Dial ??= new(); c.Dial.Color ??= "#2EBE6E"; c.Dial.SaverShows ??= "reloj"; if (c.Dial.Pictures is not { Length: 5 }) c.Dial.Pictures = new string[5];
        c.BatteryHidden ??= new(); c.Gadgets = (c.Gadgets ?? new()).Where(g => g.Value is not null).ToDictionary(g => g.Key, g => g.Value); c.BatteryKnown = (c.BatteryKnown ?? new()).Where(k => k?.Name is { Length: > 0 } && (k.Percent > 0 || k.Kind != "Auriculares")).ToList(); c.Obs ??= new(); c.Obs.Secret ??= ""; c.Sound ??= new(); c.Sound.Space ??= ""; c.Sound.Mic ??= ""; c.Sound.OutId ??= ""; c.Sound.Outputs ??= new(); c.Sound.MicId ??= ""; c.Sound.Fixed ??= ""; c.Sound.Usual ??= "musica"; if (c.Sound.Bands is not { Length: 10 }) c.Sound.Bands = new double[10]; c.HeadsetColor ??= "";
        if (c.Mouse.Steps is not { Count: > 0 }) c.Mouse.Steps = new() { 800, 1600, 3200 };
        c.Language ??= ""; c.Firmware = (c.Firmware ?? new()).Where(x => x.Value is { Version: not null, Latest: not null, Name: not null }).ToDictionary(x => x.Key, x => x.Value); c.Sound.Models = (c.Sound.Models ?? new()).Where(x => x.Value is { Length: > 0 }).ToDictionary(x => x.Key, x => x.Value); c.Looks = (c.Looks ?? new()).Where(x => x.Value is not null).ToDictionary(x => x.Key, x => x.Value); c.HueBridge ??= ""; c.HueKey ??= "";
        c.Mouse.Dpi = Math.Clamp(c.Mouse.Dpi, 100, 32000);
        c.Legends ??= ""; c.UpdateTold ??= ""; if (c.Bar is not { Length: 3 }) c.Bar = new[] { "", "", "" }; for (int i = 0; i < 3; i++) c.Bar[i] ??= "";
        if (!fresh && !text.Contains("\"Welcomed\"")) c.Welcomed = true;                    // was here before that page existed
        if (string.IsNullOrEmpty(c.GameKey)) c.GameKey = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
        if (string.IsNullOrEmpty(c.StreamDeckKey)) c.StreamDeckKey = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
        if (fresh && c.Ambilight.Games.Count == 0) c.Ambilight.Games.Add(AmbilightGame.Diablo4());
        c.Brightness = Math.Clamp(c.Brightness, 0, 100);
        return c;
    }

    // ---- one profile on its own, to share or keep ---------------------------------------------

    public static string Export(Profile p) => JsonSerializer.Serialize(p, Json);
    public static Profile ImportProfile(string text)
    {
        // Through the same checks as the settings file.
        var c = Parse("{\"Profiles\":[" + text + "]}"); if (!text.Contains("\"Light\"")) throw new JsonException("no es un perfil de Veletapp"); return c.Profiles[0];
    }

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public void Save()
    {
        try
        {
            // Never leave a half-written file behind if the PC goes down meanwhile.
            string tmp = FilePath + ".nuevo";
            File.WriteAllText(tmp, ToJson());
            File.Move(tmp, FilePath, true);
        }
        catch (Exception ex) { Log.Write("[Ajustes] no se pueden guardar: " + ex.Message); }
    }
}
