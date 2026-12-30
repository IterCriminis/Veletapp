using System;
using System.Collections.Generic;
using System.Linq;

namespace Veletapp.Devices;

/// <summary>What the home page puts on the desk.</summary>
internal static class Desk
{
    /// <summary>The kinds of headphones and controllers there are drawings of.</summary>
    internal static readonly (string Id, string Name)[] Headphones = { ("cascos-micro", "Cascos con micrófono"), ("cascos", "Cascos"), ("boton", "De botón"), ("goma", "De botón, alargados"), ("patilla", "De botón, blancos con patilla"), ("cable", "De cable") };
    internal static readonly (string Id, string Name)[] Pads = { ("mando-xbox", "Xbox"), ("mando-dualsense", "DualSense"), ("mando-dualshock", "DualShock"), ("mando-switch", "Switch Pro"), ("mando-joycon", "Joy-Con"), ("mando-stadia", "Stadia"), ("mando", "Otro mando") };

    /// <summary>Which drawing suits a device, going by its name; for keyboards, their size and what they have. "" = its kind has only one.</summary>
    internal static string Look(DeviceKind kind, string name)
    {
        bool Has(params string[] w) => w.Any(x => name.Contains(x, StringComparison.OrdinalIgnoreCase));
        if (kind == DeviceKind.Auriculares)
            return Has("airpods max") ? "cascos" : Has("airpods", "earpods") ? "patilla"
                : Has("realtek", "high definition audio", "conexant", "cirrus", "wired", "cable") ? "cable"
                : Has("galaxy buds", "pixel buds", "wf-", "airdots", "liberty", "jabra elite", "powerbeats", "beats fit", "quietcomfort earbuds", "quietcomfort ultra earbuds", "momentum true", "fairbuds") ? "boton"
                : Has("earphone", "earbud", "buds", "enco", "earfun", "true wireless", "tws", "ear (") || name.StartsWith("Ear", StringComparison.OrdinalIgnoreCase) ? "goma"
                : Has("wh-", "quietcomfort", "qc35", "qc45", "momentum", "tune ", "beats", "life q", "space q", "space one", "px7", "px8", "major", "headphones") ? "cascos" : "cascos-micro";
        if (kind == DeviceKind.Mando)
            return Has("stadia") ? "mando-stadia" : Has("dualsense") ? "mando-dualsense" : Has("joy-con") ? "mando-joycon" : Has("xbox") ? "mando-xbox" : Has("8bitdo", "luna") ? "mando" : Has("dualshock") || name.Equals("Wireless Controller", StringComparison.OrdinalIgnoreCase) ? "mando-dualshock"
                : Has("switch") || name.Equals("Pro Controller", StringComparison.OrdinalIgnoreCase) ? "mando-switch" : "mando";
        return kind == DeviceKind.Teclado ? Keyboard.BoardShape.SpecOf(name) : kind == DeviceKind.Raton ? Keyboard.BoardShape.MouseOf(name) : "";
    }

    /// <summary>Headphones plugged in that nobody else knows of: on a cable, or with a receiver of their own.
    /// An output that belongs to a known device says nothing about whether it is on.</summary>
    internal static IEnumerable<Shown> Plugged(IEnumerable<string> outputs, IEnumerable<string> known)
    {
        var names = known.Where(n => n.Length > 2).ToArray();
        foreach (string o in outputs.Distinct())
            if (!names.Any(n => o.Contains(n, StringComparison.OrdinalIgnoreCase)) && !o.Contains("controller", StringComparison.OrdinalIgnoreCase) && !o.Contains("Hands-Free", StringComparison.OrdinalIgnoreCase))
                yield return new Shown(DeviceKind.Auriculares, o, "Conectado", "sonido");
    }

    internal sealed record Shown(DeviceKind Kind, string Name, string Note, string Page);

    /// <summary>What is connected and switched on right now: the mouse and headset we control first, then the rest.
    /// A sleeping device answers nobody, so it isn't here until it wakes.</summary>
    internal static List<Shown> Awake(IEnumerable<Gadget> gadgets, IReadOnlyList<DeviceState> states, IReadOnlyList<DeviceState> away, int? dpi)
    {
        var l = new List<Shown>(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var g in gadgets.OrderBy(g => g.Main ? 0 : 1).ThenBy(g => g.Kind))
        {
            var s = states.FirstOrDefault(x => x.Name == g.Name); if (s is { Online: false } || !seen.Add(g.Name)) continue;
            // Its receiver may still be there while the device itself is off.
            if (s is null && away.Any(x => x.Name.Equals(g.Name, StringComparison.OrdinalIgnoreCase))) continue;
            l.Add(new Shown(g.Kind, g.Name, (s is null ? "Conectado" : Charge(s)) + (g.Main && g.Kind == DeviceKind.Raton && dpi is int d ? $", {d} DPI" : ""), g.Kind == DeviceKind.Raton && g.Main ? "raton" : g.Kind == DeviceKind.Auriculares ? "sonido" : "aparatos"));
        }
        // Connected but silent about its battery: a controller may be here twice, once with its battery.
        bool pad = states.Any(s => s.Online && s.Kind == DeviceKind.Mando);
        foreach (var s in states.Concat(away.Where(x => x.Kind != DeviceKind.Mando || !pad)).Where(s => s.Online)) if (seen.Add(s.Name)) l.Add(new Shown(s.Kind, s.Name, Charge(s), s.Kind == DeviceKind.Auriculares ? "sonido" : "baterias"));
        return l;
        static string Charge(DeviceState s) => s.Percent < 0 ? "Conectado" : (s.Charging ? "Cargando, " : "") + s.Short;
    }
}
