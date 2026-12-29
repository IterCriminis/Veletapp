using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;
using Veletapp.Core;

namespace Veletapp.Sound;

/// <summary>Decides how the headset should sound and hands it to Equalizer APO, the free filter
/// that runs inside Windows' own audio engine.</summary>
internal sealed class Equalizer
{
    private const string Mine = "veletapp.txt";
    private readonly Config _c; private readonly object _gate = new(); private string _written = ""; private string? _program;

    public string Current { get; private set; } = "neutro";
    /// <summary>Why the current one was chosen, for the person.</summary>
    public string Why { get; private set; } = "";
    public string? Problem { get; private set; }
    public event Action? Changed;

    private readonly System.Threading.Timer _look; private string _profile = ""; private string _seen = ""; private int _busy;
    /// <summary>Outputs known to Windows, and whether each is to be equalized.</summary>
    public (Audio.Device Device, bool On, bool Ready)[] Outputs { get; private set; } = Array.Empty<(Audio.Device, bool, bool)>();
    /// <summary>Headphones have just been connected and Equalizer APO hasn't been switched on for them.</summary>
    public event Action<string>? NeedsTick; private readonly HashSet<string> _told = new();

    /// <summary>What flattens each model.</summary>
    public Measured Models { get; }

    public Equalizer(Config c) { _c = c; Models = new Measured(c); Models.Ready += () => { Update(null, _profile); Models.Look(OnEars()); Changed?.Invoke(); }; _look = new System.Threading.Timer(_ => Look(), null, 3000, 4000); }

    /// <summary>Notices headphones that come and go, whatever they are.</summary>
    private void Look()
    {
        if (System.Threading.Interlocked.Exchange(ref _busy, 1) == 1) return;
        try
        {
            string now = string.Join("|", Audio.KnownOutputs().Select(d => d.Guid + d.Here)); if (now == _seen) return; _seen = now;
            Update(null, _profile);
            foreach (var o in Outputs.Where(o => o.Device.Here && o.On))
            {
                Log.Write($"[Sonido] auriculares «{o.Device.Name}»: {(o.Ready ? "con ecualizador" : "falta marcarlos en Equalizer APO")}");
                if (!o.Ready && Folder is not null && _told.Add(o.Device.Guid)) NeedsTick?.Invoke(o.Device.Name);
            }
            Models.Look(OnEars()); Changed?.Invoke();
        }
        catch (Exception ex) { Log.Write("[Sonido] salidas: " + ex.Message); }
        finally { _busy = 0; }
    }

    private string[] OnEars() => Outputs.Where(o => o.On).Select(o => o.Device.Name).Distinct().ToArray();
    /// <summary>The measured model an output is; null = no correction.</summary>
    public void ChooseModel(string output, Measured.Model? m) { Models.Choose(output, m); Update(null, _profile); Models.Look(OnEars()); }
    /// <summary>The correction of the headphones in use, to draw it.</summary>
    public System.Collections.Generic.List<SoundPresets.Filter>? Correction => !_c.Sound.Correct ? null : Outputs.Where(o => o.On).OrderByDescending(o => o.Device.Here).Select(o => Models.For(o.Device.Name)).FirstOrDefault(f => f is not null);

    public void Choose(Audio.Device d, bool on) { lock (_gate) _c.Sound.Outputs[d.Guid] = on; Update(null, _profile); }

    /// <summary>Equalizer APO only works on the outputs ticked in its own window.</summary>
    private static bool Ready(string guid)
    {
        try
        {
            using var lm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var fx = lm.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\" + guid + @"\FxProperties"); if (fx is null) return false;
            foreach (var n in fx.GetValueNames())
                foreach (var v in fx.GetValue(n) switch { string s => new[] { s }, string[] many => many, _ => Array.Empty<string>() })
                    if (Guid.TryParse(v, out _)) { using var k = lm.OpenSubKey(@"SOFTWARE\Classes\CLSID\" + v + @"\InprocServer32"); if (k?.GetValue(null) is string dll && dll.Contains("EqualizerAPO", StringComparison.OrdinalIgnoreCase)) return true; }
            return false;
        }
        catch { return true; }      // can't tell: don't bother the person
    }

    /// <summary>The window where outputs are ticked. Windows asks for permission.</summary>
    public static void OpenSelector()
    {
        try
        {
            using var k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(@"SOFTWARE\EqualizerAPO"); string dir = k?.GetValue("InstallPath") as string ?? @"C:\Program Files\EqualizerAPO";
            if (new[] { "DeviceSelector.exe", "Configurator.exe" }.Select(f => Path.Combine(dir, f)).FirstOrDefault(File.Exists) is { } exe) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = true });
        }
        catch (Exception ex) { Log.Write("[Sonido] selector: " + ex.Message); }
    }

    public static string? Folder
    {
        get
        {
            try { using var k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(@"SOFTWARE\EqualizerAPO"); return k?.GetValue("ConfigPath") is string s && Directory.Exists(s) ? s : null; }
            catch { return null; }
        }
    }

    /// <summary>Call when the program in front, the profile or the settings change.</summary>
    public void Update(string? program, string profileSound)
    {
        lock (_gate)
        {
            if (program is not null) _program = program; _profile = profileSound;
            string id; string why;
            if (_c.Sound.Fixed != SoundPresets.Auto) { id = _c.Sound.Fixed; why = "Elegido a mano"; }
            else if (profileSound != "") { id = profileSound; why = "Por el perfil activo"; }
            else if (SoundPresets.ForProgram(_program) is { } known) { id = known; why = $"Por {_program}"; }
            else { id = _c.Sound.Usual; why = "El habitual"; }
            if (id != SoundPresets.Own && SoundPresets.Find(id) is null) id = "neutro";
            bool news = id != Current || why != Why; Current = id; Why = why;
            Write();
            if (news) Changed?.Invoke();
        }
    }

    public double[] Bands(string id) => id == SoundPresets.Own ? _c.Sound.Bands : SoundPresets.Find(id)?.Bands ?? new double[10];

    public static readonly (string Id, string Name)[] Spaces = { ("", "Normal"), ("altavoces", "Altavoces"), ("amplio", "Amplio") };
    public static readonly (string Id, string Name, string Lines)[] Mics =
    {
        ("", "Sin cambios", ""),
        ("clara", "Voz clara", "Filter: ON HP Fc 90 Hz\r\nFilter: ON PK Fc 250 Hz Gain -3 dB Q 1\r\nFilter: ON PK Fc 3500 Hz Gain 3 dB Q 1\r\nFilter: ON HSC Fc 9000 Hz Gain 2 dB Q 0.7\r\n"),
        ("radio", "Locutor", "Filter: ON HP Fc 70 Hz\r\nFilter: ON LSC Fc 160 Hz Gain 4 dB Q 0.7\r\nFilter: ON PK Fc 400 Hz Gain -4 dB Q 1.2\r\nFilter: ON PK Fc 3000 Hz Gain 4 dB Q 1\r\nFilter: ON HSC Fc 9000 Hz Gain 3 dB Q 0.7\r\n"),
        ("ruido", "Quitar zumbidos y golpes", "Filter: ON HP Fc 130 Hz\r\nFilter: ON HP Fc 130 Hz\r\nFilter: ON PK Fc 300 Hz Gain -2 dB Q 1\r\n"),
        ("siseo", "Suavizar las eses", "Filter: ON HP Fc 90 Hz\r\nFilter: ON PK Fc 6500 Hz Gain -5 dB Q 2\r\nFilter: ON HSC Fc 10000 Hz Gain -3 dB Q 0.7\r\n"),
    };

    private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    internal static string Script(double[] bands, IEnumerable<SoundPresets.Filter>? correct, double strength, string device, string space = "")
    {
        var f = SoundPresets.Filters(bands, correct, strength); var s = new StringBuilder();
        // Mixing channels adds up to this much on top of the filters.
        double extra = space switch { "altavoces" => -3.3, "amplio" => -4.1, _ => 0 };
        s.Append("Device: ").Append(device).Append("\r\nPreamp: ").Append(N(SoundPresets.Headroom(f) + extra)).Append(" dB\r\n");
        foreach (var x in f) s.Append($"Filter: ON {(x.Kind == 'P' ? "PK" : x.Kind == 'L' ? "LSC" : "HSC")} Fc {N(x.Hz)} Hz Gain {N(x.Gain)} dB Q {N(x.Q)}\r\n");
        // Each ear also hears the other side a moment later and duller, as with speakers in a room.
        if (space == "altavoces") s.Append("Copy: VL=L VR=R\r\nChannel: VL VR\r\nFilter: ON LP Fc 700 Hz\r\nDelay: 0.3 ms\r\nChannel: all\r\nCopy: L=L+0.45*VR R=R+0.45*VL\r\n");
        if (space == "amplio") s.Append("Copy: VL=L VR=R\r\nCopy: L=1.3*VL+-0.3*VR R=1.3*VR+-0.3*VL\r\n");
        return s.ToString();
    }

    /// <summary>The headset and its microphone share a name, so they are told apart by identifier.</summary>
    private string? Build()
    {
        var q = _c.Sound;
        Outputs = Audio.KnownOutputs().Select(d => (d, q.Outputs.TryGetValue(d.Guid, out bool own) ? own : Audio.OnEars(d.Name, d.Shape), Ready(d.Guid))).ToArray();
        if (!q.On) return "# Veletapp: apagado\r\n";
        var ears = Outputs.Where(o => o.On).ToArray();
        if (Audio.Inputs().FirstOrDefault(d => d.Name.Contains("VIRTUOSO", StringComparison.OrdinalIgnoreCase)) is { } i) q.MicId = i.Guid;
        if (ears.Length == 0) return null;
        var s = new StringBuilder("# Lo escribe Veletapp. Los cambios hechos a mano se pierden.\r\n");
        // Each with the correction of its own model: that of another one would do harm.
        foreach (var o in ears) s.Append(Script(Bands(Current), q.Correct ? Models.For(o.Device.Name) : null, q.Strength / 100.0, o.Device.Guid, q.Space));
        if (q.MicId != "" && (q.Mic != "" || q.MicGain != 0)) s.Append("Device: ").Append(q.MicId).Append("\r\nPreamp: ").Append(N(q.MicGain)).Append(" dB\r\n").Append(Mics.FirstOrDefault(m => m.Id == q.Mic).Lines ?? "");
        return s.Append("Device: all\r\n").ToString();
    }

    private void Write()
    {
        if (Folder is not { } dir) { Problem = "falta"; return; }
        if (Build() is not { } text) { Problem = "no hay ninguno marcado como auriculares"; return; }
        if (text == _written) { Problem = null; return; }
        try
        {
            string main = Path.Combine(dir, "config.txt"), line = "Include: " + Mine;
            File.WriteAllText(Path.Combine(dir, Mine), text);
            string now = File.Exists(main) ? File.ReadAllText(main) : "";
            if (!now.Split('\n').Any(l => l.Trim().Equals(line, StringComparison.OrdinalIgnoreCase)))
            {
                string copy = Path.Combine(dir, "config.antes-de-veletapp.txt");
                if (now != "" && !File.Exists(copy)) File.WriteAllText(copy, now);
                File.WriteAllText(main, now + (now == "" || now.EndsWith('\n') ? "" : "\r\n") + line + "\r\n");
            }
            _written = text; Problem = null; Log.Write($"[Sonido] {Current} ({Why})");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Problem = ex.Message; Log.Write("[Sonido] " + ex.Message); }
    }
}
