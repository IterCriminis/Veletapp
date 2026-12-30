using System;
using System.Collections.Generic;
using System.Linq;

namespace Veletapp.Sound;

/// <summary>A way of sounding: ten bands from 32 Hz to 16 kHz, in dB.</summary>
internal sealed record SoundPreset(string Id, string Name, string Note, double[] Bands);

internal static class SoundPresets
{
    public static readonly int[] Hz = { 32, 64, 125, 250, 500, 1000, 2000, 4000, 8000, 16000 };
    public const string Auto = "", Own = "propio";

    private static SoundPreset P(string id, string name, string note, params double[] b) => new(id, name, note, b);
    public static readonly SoundPreset[] All =
    {
        P("neutro", "Neutro", "Sin cambios, solo la corrección de los auriculares", 0, 0, 0, 0, 0, 0, 0, 0, 0, 0),
        P("fps", "FPS competitivo", "Pasos y recargas por delante de explosiones", -6, -5, -4, -2, -1, 1, 3.5, 4.5, 2, 0),
        P("fpsacc", "FPS de campaña", "Disparos con cuerpo sin perder los pasos", 2, 2, 1, -1, -1, 0, 2, 3, 2, 1),
        P("royale", "Battle royale", "Pasos, vehículos y disparos lejanos", -4, -3, -2, -1, 0, 1, 3, 4, 3, 1),
        P("sigilo", "Sigilo", "Detalles pequeños más presentes", -3, -2, -1, 0, 1, 2, 3, 3, 3, 2),
        P("accion", "Acción y aventura", "Impacto y ambiente", 3, 3, 2, 0, -1, 0, 1, 2, 2, 1),
        P("arpg", "ARPG y hack and slash", "Golpes, hechizos y botín", 4, 3, 2, 0, -1, 0, 1.5, 2.5, 2.5, 1.5),
        P("rpg", "RPG", "Música y diálogos", 2, 2, 1, 0, 0.5, 1, 1.5, 1, 1.5, 2),
        P("rts", "RTS y estrategia", "Voces y alertas claras durante horas", -1, -1, 0, 0, 1, 2, 2, 1, 0.5, 0),
        P("moba", "MOBA", "Habilidades y avisos", -1, 0, 0, 0, 1, 2, 3, 2.5, 1, 0),
        P("mmo", "MMO", "Equilibrado, con las voces delante", 1, 1, 1, 0, 0.5, 1.5, 2, 1, 1, 1),
        P("terror", "Terror", "Susurros y crujidos, graves con peso", 3, 2, 0, -1, 0, 1, 3, 3, 3, 2),
        P("carreras", "Carreras", "Motor y neumáticos", 4, 3.5, 2, 1, 0, 0, 1, 2, 2, 1),
        P("simulacion", "Simulación y vuelo", "Motores y radio", 2, 2, 2, 1, 0, 1, 1.5, 1, 1, 0),
        P("deportes", "Deportes", "Estadio y comentaristas", 1, 1, 0, 0, 1, 2, 2, 1, 1, 0),
        P("lucha", "Lucha", "Golpes secos", 3, 3.5, 2, 0, 0, 1, 2, 2, 1, 0),
        P("superviv", "Supervivencia y mundo abierto", "Entorno y amenazas", 1, 1, 1, 0, 0, 1, 2, 3, 2, 1),
        P("aventura", "Aventura y puzles", "Voces y ambiente con calma", 0, 0, 0, 0, 0.5, 1.5, 2, 1, 1, 1),
        P("plataformas", "Plataformas e indie", "Alegre y ligero", 2, 2, 1, 0, 0, 1, 1, 1.5, 2, 2),
        P("ritmo", "Juegos musicales", "Ritmo y brillo", 4, 3, 1, 0, 0, 0.5, 1, 2, 3, 3),
        P("cine", "Cine y series", "Diálogos claros y graves de sala", 4.5, 4, 2, -0.5, 0, 1.5, 2.5, 1.5, 1, 2),
        P("musica", "Música", "Graves y agudos algo realzados", 3, 2.5, 1, 0, -0.5, 0, 0.5, 1, 2, 2.5),
        P("voz", "Voz y pódcast", "Llamadas, Discord, pódcast", -6, -4, -1, 0, 1, 2.5, 3, 2, 0, -2),
        P("noche", "Noche", "Sin golpes de graves ni agudos molestos", -5, -4, -2, 0, 1, 1.5, 1, 0, -2, -3),
    };
    public static SoundPreset? Find(string? id) => All.FirstOrDefault(p => p.Id == id);

    /// <summary>Known programs. Anything else may be given its sound in its profile.</summary>
    private static readonly Dictionary<string, string> Programs = Build(
        ("fps", "cs2 csgo VALORANT-Win64-Shipping RainbowSix RainbowSix_Vulkan Overwatch xDefiant TheFinals Discovery cod HaloInfinite SplitgateII-Win64-Shipping hll-win64-shipping EscapeFromTarkov Squad SquadGame ReadyOrNot-Win64-Shipping MarvelRivals_Shipping Marvel-Win64-Shipping bf2042 bf6 battlefieldv"),
        ("fpsacc", "DOOMEternalx64vk DOOMTheDarkAges Cyberpunk2077 MetroExodus Borderlands3 Borderlands4 destiny2 FarCry5 FarCry6 Bioshockinfinite TitanFall2 helldivers2 DeepRockGalactic FSD-Win64-Shipping left4dead2"),
        ("royale", "FortniteClient-Win64-Shipping r5apex r5apex_dx12 TslGame"),
        ("arpg", "Diablo_IV Diablo?IV Diablo?III Diablo?III64 D2R PathOfExile PathOfExileSteam PathOfExile_x64 PathOfExile_x64Steam LastEpoch Last?Epoch Grim?Dawn Hades Hades2 TaskbarHero"),
        ("rpg", "bg3 bg3_dx11 witcher3 eldenring nightreign Starfield SkyrimSE Fallout4 FFXVI ffxvi ffvii_remake FF7Rebirth SandFall-Win64-Shipping KingdomCome HogwartsLegacy P5R P3R Metaphor DarkSoulsIII sekiro LOTF2-Win64-Shipping"),
        ("rts", "AoE2DE_s RelicCardinal AoMRT_s SC2_x64 StarCraft Warcraft?III CivilizationVI CivilizationVII_Win64_DX12_FinalRelease Civ6 Civ7 Warhammer3 Rome2 totalwar RelicCoH3 stellaris hoi4 ck3 eu4 eu5 victoria3 HeroesOldenEra XCom2 factorio Anno1800 Anno117 Cities2 FrostPunk2-Win64-Shipping Manor?Lords"),
        ("moba", "League?of?Legends dota2 HeroesOfTheStorm_x64 Smite2 project8 deadlock"),
        ("mmo", "Wow WowClassic ffxiv_dx11 Gw2-64 eso64 NewWorld LOSTARK TL ThroneAndLiberty BlackDesert64 Albion-Online exefile"),
        ("terror", "DeadByDaylight-Win64-Shipping re2 re3 re4 re7 re8 re9 Phasmophobia AlanWake2 DeadSpace Outlast OPP-Win64-Shipping AI SILENTHILL2-Win64-Shipping SHf-Win64-Shipping Lethal?Company REPO"),
        ("carreras", "ForzaHorizon5 ForzaHorizon6 forza_steamworks_release_final F1_24 F1_25 AC2-Win64-Shipping AssettoCorsaEVO acs iRacingSim64DX11 dirtrally2 EAWRC NeedForSpeedUnbound BeamNG.drive.x64 RocketLeague"),
        ("simulacion", "FlightSimulator FlightSimulator2024 aces DCS X-Plane eurotrucks2 amtrucks FarmingSimulator2025Game EliteDangerous64 StarCitizen KSP_x64 elite"),
        ("deportes", "FC24 FC25 FC26 FC27 NBA2K25 NBA2K26 NBA2K27 fm fm26 eFootball"),
        ("lucha", "StreetFighter6 Polaris-Win64-Shipping MK12 MK1 GGST-Win64-Shipping DBFighterZ-Win64-Shipping SparkingZERO-Win64-Shipping"),
        ("superviv", "RustClient ArkAscended ShooterGame DayZ_x64 valheim Minecraft.Windows javaw Palworld-Win64-Shipping Subnautica Subnautica2 SonsOfTheForest TheForest NMS Enshrouded ConanSandbox VRising ProjectZomboid64 7DaysToDie Terraria GTA5 GTA5_Enhanced RDR2"),
        ("accion", "GoW GoWR HorizonForbiddenWest Spider-Man Spider-Man2 tlou-i tlou-ii GhostOfTsushima ACShadows ACValhalla ACMirage TombRaider SOTTR IndianaJones TheGreatCircle StellarBlade SB-Win64-Shipping b1-Win64-Shipping MonsterHunterWilds MonsterHunterWorld DevilMayCry5"),
        ("plataformas", "Hollow?Knight Hollow?Knight?Silksong Celeste Cuphead ori HollowKnight Stardew?Valley Balatro Dead?Cells"),
        ("ritmo", "osu! Beat?Saber HiFiRush Rocksmith2014 clonehero"),
        ("cine", "vlc mpc-hc64 mpc-be64 PotPlayerMini64 mpv Plex PlexHTPC Netflix PrimeVideo DisneyPlus kodi stremio Video.UI Microsoft.Media.Player"),
        ("musica", "Spotify TIDAL AppleMusic foobar2000 MusicBee AIMP Deezer"),
        ("voz", "Zoom ms-teams Teams"));

    private static Dictionary<string, string> Build(params (string Preset, string Names)[] t)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (p, names) in t) foreach (string n in names.Split(' ')) d.TryAdd(n.Replace('?', ' '), p);     // ? stands for a space
        return d;
    }
    /// <summary>A known game, not a player or a call.</summary>
    public static bool IsGame(string? process) => ForProgram(process) is not (null or "cine" or "musica" or "voz");
    /// <summary>The programs known for a sound, as Windows names them.</summary>
    public static IEnumerable<string> ProgramsOf(string sound) => Programs.Where(p => p.Value == sound).Select(p => p.Key);
    public static string? ForProgram(string? process) => process is not null && Programs.TryGetValue(process, out var p) ? p : GameLibrary.KindOf(process);

    // ---- filters ---------------------------------------------------------------------------

    internal readonly record struct Filter(char Kind, double Hz, double Gain, double Q);     // P bell, L low shelf, H high shelf

    /// <summary>What flattens the Virtuoso's own response. Computed by the AutoEq project (MIT) from
    /// Rtings' measurement of the Virtuoso SE, which shares its drivers.</summary>
    private static readonly Filter[] Virtuoso =
    {
        new('L', 105, 4.4, 0.70), new('P', 148, -5.5, 0.55), new('P', 432, 9.0, 1.42), new('P', 249, -3.1, 1.92), new('P', 956, -1.9, 1.85),
        new('H', 10000, 2.4, 0.70), new('P', 3104, 3.0, 3.39), new('P', 5655, 2.7, 4.19), new('P', 2172, -1.3, 4.72), new('P', 1488, -0.6, 3.76),
    };

    internal static List<Filter> VirtuosoFilters => Virtuoso.ToList();

    internal static List<Filter> Filters(double[] bands, IEnumerable<Filter>? correction, double strength = 1)
    {
        var f = new List<Filter>();
        if (correction is not null) f.AddRange(correction);
        for (int i = 0; i < Hz.Length && i < bands.Length; i++) if (Math.Abs(bands[i] * strength) > 0.05) f.Add(new('P', Hz[i], Math.Clamp(bands[i] * strength, -12, 12), 1.41));
        return f;
    }

    /// <summary>dB that a filter adds at a frequency (the usual "audio EQ cookbook" biquads, 48 kHz).</summary>
    internal static double Response(Filter f, double hz)
    {
        double A = Math.Pow(10, f.Gain / 40), w = 2 * Math.PI * f.Hz / 48000, c = Math.Cos(w), al = Math.Sin(w) / (2 * f.Q), r = 2 * Math.Sqrt(A) * al;
        double b0, b1, b2, a0, a1, a2;
        if (f.Kind == 'P') { b0 = 1 + al * A; b1 = -2 * c; b2 = 1 - al * A; a0 = 1 + al / A; a1 = -2 * c; a2 = 1 - al / A; }
        else
        {
            double s = f.Kind == 'L' ? 1 : -1;
            b0 = A * (A + 1 - s * (A - 1) * c + r); b1 = s * 2 * A * (A - 1 - s * (A + 1) * c); b2 = A * (A + 1 - s * (A - 1) * c - r);
            a0 = A + 1 + s * (A - 1) * c + r; a1 = s * -2 * (A - 1 + s * (A + 1) * c); a2 = A + 1 + s * (A - 1) * c - r;
        }
        double v = 2 * Math.PI * hz / 48000, c1 = Math.Cos(v), c2 = Math.Cos(2 * v), s1 = Math.Sin(v), s2 = Math.Sin(2 * v);
        double nr = b0 + b1 * c1 + b2 * c2, ni = b1 * s1 + b2 * s2, dr = a0 + a1 * c1 + a2 * c2, di = a1 * s1 + a2 * s2;
        return 10 * Math.Log10((nr * nr + ni * ni) / (dr * dr + di * di));
    }

    /// <summary>How much to turn everything down so that no boost distorts.</summary>
    internal static double Headroom(List<Filter> f)
    {
        double top = 0;
        for (double hz = 20; hz < 20000; hz *= 1.03) { double s = 0; foreach (var x in f) s += Response(x, hz); top = Math.Max(top, s); }
        return -Math.Ceiling(top * 10) / 10;
    }
}
