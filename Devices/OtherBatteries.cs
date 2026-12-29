using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Veletapp.Core;

namespace Veletapp.Devices;

/// <summary>Batteries of everything else: what Windows knows about Bluetooth devices, and Xbox,
/// PlayStation and Switch controllers. Only looks; never changes anything unless asked to.</summary>
internal sealed class OtherBatteries : IDisposable
{
    private readonly Config _cfg; private readonly Action _changed; private readonly AutoResetEvent _wake = new(false); private volatile bool _stop; private readonly HashSet<string> _said = new();
    public DeviceState[] States { get; private set; } = Array.Empty<DeviceState>();
    /// <summary>Paired by Bluetooth but not here now, with the last figure Windows kept.</summary>
    public DeviceState[] Away { get; private set; } = Array.Empty<DeviceState>();
    /// <summary>A PlayStation controller is connected but keeps its battery to itself.</summary>
    public bool SilentPad { get; private set; }

    public OtherBatteries(Config cfg, Action changed) { _cfg = cfg; _changed = changed; new Thread(Run) { IsBackground = true, Name = "Veletapp baterías" }.Start(); }
    public void Look() => _wake.Set();
    public void Dispose() { _stop = true; _wake.Set(); }

    private void Run()
    {
        while (!_stop)
        {
            var all = new List<DeviceState>();
            Part("Bluetooth", () => all.AddRange(Bluetooth()));
            Part("mandos", () => all.AddRange(Pads()));
            Part("Xbox", () => all.AddRange(Xbox(all.Count(d => d.Online && d.Kind == DeviceKind.Mando && d.Name.Contains("xbox", StringComparison.OrdinalIgnoreCase)))));
            var away = all.Where(d => d.Percent < 0 ? !d.Online || d.Kind != DeviceKind.Mando || !all.Any(o => o.Id.StartsWith("hid-")) : !d.Online).OrderBy(d => d.Name).ToArray(); all.RemoveAll(d => !d.Online || d.Percent < 0);
            var now = all.GroupBy(d => d.Id).Select(g => g.First()).OrderBy(d => d.Kind).ThenBy(d => d.Name).ToArray();
            if (!now.SequenceEqual(States) || !away.SequenceEqual(Away)) { States = now; Away = away; _changed(); }
            _wake.WaitOne(10000);
        }
    }
    private void Part(string name, Action a) { try { a(); } catch (Exception ex) { Say($"[Baterías] {name}: {ex.Message}"); } }
    private void Say(string s) { if (_said.Add(s)) Log.Write(s); }

    // ---- Bluetooth -------------------------------------------------------------------------

    private static readonly Guid Battery = new("104EA319-6EE2-4701-BD47-8DDBF425BBE5"), Link = new("83DA6326-97A6-4088-9453-A1923F573B29"), Container = new("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C"), Naming = new("A45C254E-DF1C-4EFD-8020-67D146A850E0"), Bt = new("2BD67D8B-8BEB-48D5-87E0-6CDA3428040A");

    private sealed class Node { public string? Name; public int? Percent; public bool? Connected; public int Class; }

    private IEnumerable<DeviceState> Bluetooth()
    {
        // One device is many entries (its audio, its keys...): they share a container.
        var found = new Dictionary<Guid, Node>();
        foreach (string branch in new[] { "BTHENUM", "BTHLE", "BTHLEDEVICE", "BTHHFENUM" })
            foreach (string id in Ids(branch))
            {
                if (CM_Locate_DevNodeW(out uint n, id, 0) != 0 || Get(n, Container, 2) is not { Length: 16 } c) continue;
                var key = new Guid(c); if (key == Guid.Empty) continue;
                if (!found.TryGetValue(key, out var o)) found[key] = o = new Node();
                if (Get(n, Battery, 2) is { Length: 1 } b && b[0] <= 100) o.Percent = b[0];
                if (!id.Contains("\\DEV_", StringComparison.OrdinalIgnoreCase)) continue;       // the device itself
                if (Get(n, Naming, 14) is { Length: > 2 } name) o.Name = Encoding.Unicode.GetString(name).TrimEnd('\0');
                if (Get(n, Link, 15) is { Length: >= 1 } link) o.Connected = (o.Connected ?? false) | link[0] != 0;
                if (Get(n, Bt, 10) is { Length: 4 } cod) o.Class = BitConverter.ToInt32(cod);
            }
        foreach (var (id, o) in found)
        {
            if (o.Name is null) continue;
            if (o.Name.EndsWith(" - Find My")) o.Name = o.Name[..^10];          // what Apple adds to its own
            Say($"[Baterías] Bluetooth «{o.Name}»: {(o.Percent is int p ? p + " %" : "sin dato")}, {(o.Connected is bool on ? on ? "conectado" : "desconectado" : "no dice si está conectado")}, clase {o.Class:X6}");
            yield return new DeviceState(KindOf(o.Class, o.Name), o.Name.Trim(), o.Percent ?? -1, false, o.Connected ?? o.Percent is not null) { Id = "bt-" + id.ToString("N") };
        }
    }

    /// <summary>From what the device says it is, or failing that, from its name.</summary>
    internal static DeviceKind KindOf(int cls, string name)
    {
        int major = cls >> 8 & 31, minor = cls >> 2 & 63;
        if (major == 2) return DeviceKind.Movil;
        if (major == 4) return minor is 5 or 7 or 10 ? DeviceKind.Altavoz : DeviceKind.Auriculares;
        if (major == 5) return (minor & 15) is 1 or 2 ? DeviceKind.Mando : (minor >> 4) switch { 1 => DeviceKind.Teclado, 2 => DeviceKind.Raton, 3 => DeviceKind.Teclado, _ => DeviceKind.Otro };
        bool Has(params string[] w) => w.Any(x => name.Contains(x, StringComparison.OrdinalIgnoreCase));
        return Has("xbox", "controller", "mando", "gamepad", "dualsense", "dualshock", "joy-con", "8bitdo", "stadia", "luna") ? DeviceKind.Mando : Has("mouse", "ratón", "raton", "mx master", "mx anywhere") ? DeviceKind.Raton : Has("keyboard", "teclado", "keys") ? DeviceKind.Teclado
            : Has("buds", "pods", "earphone", "headphone", "head", "auricular", "wh-", "wf-") ? DeviceKind.Auriculares : Has("speaker", "altavoz", "soundbar", "jbl") ? DeviceKind.Altavoz : Has("iphone", "galaxy", "pixel", "phone") ? DeviceKind.Movil : DeviceKind.Otro;
    }

    private static IEnumerable<string> Ids(string branch)
    {
        const uint present = 0x101;
        if (CM_Get_Device_ID_List_SizeW(out int n, branch, present) != 0 || n < 2) return Array.Empty<string>();
        var b = new char[n]; return CM_Get_Device_ID_ListW(branch, b, n, present) != 0 ? Array.Empty<string>() : new string(b).Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }

    private static byte[]? Get(uint node, Guid set, int id)
    {
        var k = new Key { Set = set, Id = id }; int n = 0;
        if (CM_Get_DevNode_PropertyW(node, ref k, out _, null, ref n, 0) != 0x1A || n is 0 or > 4096) return null;     // "needs this much room"
        var b = new byte[n]; return CM_Get_DevNode_PropertyW(node, ref k, out _, b, ref n, 0) == 0 ? b : null;
    }

    // ---- PlayStation and Switch: it comes in the messages they send while playing ---------------

    private IEnumerable<DeviceState> Pads()
    {
        var list = new List<DeviceState>(); bool silent = false;
        foreach (var i in HidPort.List(0x054C, 0x057E).Where(i => i.UsagePage == 1 && i.Usage is 4 or 5))
        {
            string? name = i.Vendor == 0x057E ? (i.Product is 0x2009 ? "Mando Pro de Switch" : i.Product is 0x2006 or 0x2007 ? "Joy-Con" : null)
                : i.Product switch { 0x0CE6 => "DualSense", 0x0DF2 => "DualSense Edge", 0x05C4 or 0x09CC or 0x0BA0 => "DualShock 4", _ => null };
            if (name is null) continue;
            if (_cfg.WakePads && i.Vendor == 0x054C && i.InLength > 70) HidPort.Feature(i, name.StartsWith("DualSense") ? 5 : 2, name.StartsWith("DualSense") ? 41 : 37);
            using var p = HidPort.Open(i); if (p is null) continue;
            var r = p.Listen(x => Read(i.Vendor, i.Product, x) is not null, 500);
            if (r is not null && Read(i.Vendor, i.Product, r) is { } b) list.Add(new DeviceState(DeviceKind.Mando, name, b.Percent, b.Charging, true) { Id = "hid-" + i.Path.GetHashCode(StringComparison.OrdinalIgnoreCase).ToString("X8"), Rough = b.Rough });
            else if (i.Vendor == 0x054C && i.Product != 0x0BA0) silent = true;
        }
        SilentPad = silent; return list;
    }

    /// <summary>Finds the charge in a controller's message, or null if this one doesn't carry it.</summary>
    internal static (int Percent, bool Charging, bool Rough)? Read(int vendor, int product, byte[] r)
    {
        if (vendor == 0x057E)
        {
            if (r.Length < 12 || r[0] is not (0x30 or 0x21)) return null;
            int v = Math.Min(r[2] >> 5, 4); return (Math.Max(5, v * 25), (r[2] & 0x10) != 0, true);
        }
        if (product is 0x0CE6 or 0x0DF2)
        {
            int at = r[0] == 0x01 && r.Length is >= 60 and <= 64 ? 53 : r[0] == 0x31 && r.Length > 60 ? 54 : -1; if (at < 0) return null;
            int level = r[at] & 15, state = r[at] >> 4; if (state > 2) return null;
            return (state == 2 ? 100 : Math.Min(100, level * 10 + 5), state == 1, false);
        }
        else
        {
            int at = r[0] == 0x01 && r.Length is >= 60 and <= 64 ? 30 : r[0] == 0x11 && r.Length > 60 ? 32 : -1; if (at < 0) return null;
            if (product == 0x0BA0 && (r[at + 1] & 4) != 0) return null;                              // the receiver, with no controller
            int level = r[at] & 15; bool cable = (r[at] & 16) != 0;
            return (level >= 10 ? 100 : level * 10 + 5, cable && level <= 10, false);
        }
    }

    // ---- Xbox --------------------------------------------------------------------------------

    /// <param name="known">Xbox controllers already listed with their exact figure by Bluetooth.</param>
    private IEnumerable<DeviceState> Xbox(int known)
    {
        var l = new List<DeviceState>();
        for (int i = 0; i < 4; i++)
        {
            if (XInputGetBatteryInformation(i, 0, out var b) != 0 || b.Type is not (2 or 3)) continue;      // on a cable it has nothing to say
            if (known-- > 0) continue;
            l.Add(new DeviceState(DeviceKind.Mando, i == 0 ? "Mando Xbox" : $"Mando Xbox {i + 1}", b.Level switch { 0 => 5, 1 => 25, 2 => 60, _ => 100 }, false, true) { Id = "xbox-" + i, Rough = true });
        }
        return l;
    }

    [StructLayout(LayoutKind.Sequential)] private struct Power { public byte Type, Level; }
    [StructLayout(LayoutKind.Sequential)] private struct Key { public Guid Set; public int Id; }
    [DllImport("xinput1_4.dll")] private static extern int XInputGetBatteryInformation(int user, byte what, out Power p);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Get_Device_ID_List_SizeW(out int n, string filter, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Get_Device_ID_ListW(string filter, [Out] char[] b, int n, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Locate_DevNodeW(out uint node, string id, uint flags);
    [DllImport("cfgmgr32.dll")] private static extern int CM_Get_DevNode_PropertyW(uint node, ref Key k, out uint type, byte[]? b, ref int n, uint flags);
}
