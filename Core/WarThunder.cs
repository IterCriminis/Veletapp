using System;
using System.Text.Json;

namespace Veletapp.Core;

/// <summary>Reads what War Thunder serves at 127.0.0.1:8111 while it runs. Which figures there are depends
/// on the vehicle, so anything may be missing.</summary>
internal sealed class WarThunder
{
    private string _vehicle = ""; private double _most;

    internal static bool Flies(string dials) { using var d = JsonDocument.Parse(dials); return Valid(d.RootElement) && !Ground(d.RootElement); }
    private static bool Valid(JsonElement e) => GameFeed.At(e, "valid") is { ValueKind: JsonValueKind.True };
    private static bool Ground(JsonElement e) => GameFeed.Num(e, 0, "crew_total") > 0 || GameFeed.Str(e, "army") == "tank";

    /// <summary>No state = in the hangar, or in a vehicle that says nothing.</summary>
    public GameState? Read(string dials, string flight)
    {
        using var a = JsonDocument.Parse(dials); var o = a.RootElement; if (!Valid(o)) return null;
        if (Ground(o))
        {
            double crew = GameFeed.Num(o, 0, "crew_total"), alive = GameFeed.Num(o, -1, "crew_current"); if (crew <= 0 || alive < 0) return null;
            // It tells how many rounds are at hand but not how many fit: the most seen in this vehicle is the measure.
            string vehicle = GameFeed.Str(o, "type"); double rounds = GameFeed.Num(o, -1, "first_stage_ammo"); if (vehicle != _vehicle) { _vehicle = vehicle; _most = 0; }
            _most = Math.Max(_most, rounds);
            return new GameState(Math.Clamp(alive / crew, 0, 1), _most > 0 && rounds >= 0 ? rounds / _most : -1, Dead: alive <= 0);
        }
        using var b = JsonDocument.Parse(flight); var s = b.RootElement; if (!Valid(s)) return null;
        double full = GameFeed.Num(s, 0, "Mfuel0, kg"), push = GameFeed.Num(s, -1, "throttle 1, %");
        return new GameState(-1) { Fuel = full > 0 ? Math.Clamp(GameFeed.Num(s, 0, "Mfuel, kg") / full, 0, 1) : -1, Throttle = push < 0 ? -1 : push / 100, G = GameFeed.Num(s, 1, "Ny") };
    }
}
