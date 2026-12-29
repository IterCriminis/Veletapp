using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

namespace Veletapp.Core;

/// <summary>Windows' sound devices: which there are, which one is in use, the microphone's level and
/// each program's own volume.</summary>
internal static class Audio
{
    public sealed record Device(string Id, string Name)
    { /// <summary>The part of the id that names the device alone: {xxxxxxxx-…}.</summary>
        public string Guid => Id[(Id.LastIndexOf('.') + 1)..];
        public bool Here { get; init; } = true;
        /// <summary>What Windows takes it for: 1 speakers, 3 headphones, 5 headset, 9 a screen...</summary>
        public int Shape { get; init; } = -1; }

    /// <summary>Outputs that are here now and those that have been before.</summary>
    public static List<Device> KnownOutputs() => List(Render, 1 | 4 | 8);

    /// <summary>Whether it goes on the ears. Many wireless ones call themselves speakers, so the name counts too.</summary>
    public static bool OnEars(string name, int shape)
    {
        if (shape is 3 or 5) return true;
        if (shape is 8 or 9) return false;
        return Ears.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase));
    }
    private static readonly string[] Ears = { "auricular", "cascos", "headphone", "headset", "earphone", "earbud", "buds", "airpods", "pods", "virtuoso", "hyperx", "arctis", "blackshark", "kraken", "barracuda", "astro a", "pro x", "g733", "g535", "g435", "g935", "cloud ii", "cloud iii", "wh-1000", "wf-1000", "wh-ch", "quietcomfort", "momentum", "freebuds", "maxwell", "inzone", "pulse 3d", "pulse elite", "jabra", "soundcore", "tune ", "void", "hs80", "hs70" };

    private const int Render = 0, Capture = 1;
    public static List<Device> Outputs() => List(Render);
    public static List<Device> Inputs() => List(Capture);

    private static T Try<T>(Func<T> f, T otherwise) { try { return f(); } catch (Exception ex) when (ex is COMException or InvalidCastException or TypeLoadException or NotSupportedException or PlatformNotSupportedException) { return otherwise; } }
    private static IEnum Devices() => (IEnum)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"), true)!)!;

    private static List<Device> List(int flow, int mask = 1) => Try(() =>
    {
        var l = new List<Device>(); Devices().EnumAudioEndpoints(flow, mask, out var all); all.GetCount(out int n);
        for (int i = 0; i < n; i++) { all.Item(i, out var d); d.GetId(out string id); d.GetState(out int state); l.Add(new Device(id, NameOf(d) ?? id) { Here = state == 1, Shape = mask == 1 ? -1 : ShapeOf(d) }); }
        return l;
    }, new());

    private static int ShapeOf(IDev d)
    {
        if (d.OpenPropertyStore(0, out var s) < 0) return -1; var key = new Key { Set = new Guid("1DA5D803-D492-4EDD-8C23-E0C0FFEE7F0E"), Id = 0 }; s.GetValue(ref key, out var v);
        try { return v.Type == 19 ? (int)v.Pointer : -1; } finally { PropVariantClear(ref v); }
    }

    private static string? NameOf(IDev d)
    {
        d.OpenPropertyStore(0, out var s); var key = new Key { Set = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), Id = 14 }; s.GetValue(ref key, out var v);
        try { return v.Type == 31 ? Marshal.PtrToStringUni(v.Pointer) : null; } finally { PropVariantClear(ref v); }
    }

    /// <summary>Makes this the output of everything.</summary>
    public static bool Use(string nameOrId)
    {
        var d = Outputs().FirstOrDefault(x => x.Id == nameOrId || x.Name == nameOrId); if (d is null) return false;
        return Try(() => { var p = (IPolicy)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9"), true)!)!; return p.SetDefaultEndpoint(d.Id, 0) == 0 & p.SetDefaultEndpoint(d.Id, 1) == 0 & p.SetDefaultEndpoint(d.Id, 2) == 0; }, false);
    }

    /// <summary>The next output of the list, to go round them with one key.</summary>
    public static void UseNext()
    {
        var all = Outputs(); if (all.Count < 2) return;
        string? now = Try(() => { Devices().GetDefaultAudioEndpoint(Render, 1, out var d); d.GetId(out string id); return id; }, null);
        Use(all[(all.FindIndex(x => x.Id == now) + 1) % all.Count].Id);
    }

    // ---- microphone ------------------------------------------------------------------------

    /// <summary>The headset's microphone if it is there, otherwise the usual one.</summary>
    private static IVol? Mic() => Try(() =>
    {
        var e = Devices(); IDev? d = null;
        if (Inputs().FirstOrDefault(x => x.Name.Contains("VIRTUOSO", StringComparison.OrdinalIgnoreCase)) is { } mine) e.GetDevice(mine.Id, out d);
        if (d is null && e.GetDefaultAudioEndpoint(Capture, 2, out d) < 0) return null;
        var iid = typeof(IVol).GUID; return d!.Activate(ref iid, 23, IntPtr.Zero, out var o) < 0 ? null : (IVol)o;
    }, null);

    public static int? MicLevel() => Try<int?>(() => Mic() is { } m && m.GetMasterVolumeLevelScalar(out float v) >= 0 ? (int)Math.Round(v * 100) : null, null);
    public static bool? MicMuted() => Try<bool?>(() => Mic() is { } m && m.GetMute(out bool b) >= 0 ? b : null, null);
    public static void SetMicLevel(int v) => Try(() => { var g = Guid.Empty; Mic()?.SetMasterVolumeLevelScalar(Math.Clamp(v, 0, 100) / 100f, ref g); return 0; }, 0);
    public static void SetMicMuted(bool on) => Try(() => { var g = Guid.Empty; Mic()?.SetMute(on, ref g); return 0; }, 0);

    // ---- one program's volume --------------------------------------------------------------

    /// <summary>"+", "-" or "mute" on the program's own line of Windows' mixer.</summary>
    public static bool Program(string process, string what) => Try(() =>
    {
        bool any = false; bool? mute = null;
        foreach (var d in Outputs())
        {
            Devices().GetDevice(d.Id, out var dev); var iid = typeof(ISessions).GUID; if (dev.Activate(ref iid, 23, IntPtr.Zero, out var o) < 0) continue;
            if (((ISessions)o).GetSessionEnumerator(out var list) < 0) continue; list.GetCount(out int n);
            for (int i = 0; i < n; i++)
            {
                if (list.GetSession(i, out var s) < 0 || s is not ISession one || one.GetProcessId(out int pid) < 0 || pid == 0) continue;
                try { using var p = Process.GetProcessById(pid); if (!p.ProcessName.Equals(process, StringComparison.OrdinalIgnoreCase)) continue; } catch { continue; }
                var v = (ISimple)s; var g = Guid.Empty; any = true;
                if (what == "mute") { if (mute is null) { v.GetMute(out bool m); mute = !m; } v.SetMute(mute.Value, ref g); }
                else { v.GetMasterVolume(out float x); v.SetMasterVolume(Math.Clamp(x + (what == "-" ? -.05f : .05f), 0, 1), ref g); }
            }
        }
        return any;
    }, false);

    // ---- Windows' interfaces, in the exact order of their methods -----------------------------

    [StructLayout(LayoutKind.Sequential)] private struct Key { public Guid Set; public int Id; }
    [StructLayout(LayoutKind.Explicit, Size = 24)] private struct Value { [FieldOffset(0)] public short Type; [FieldOffset(8)] public IntPtr Pointer; }
    [DllImport("ole32.dll")] private static extern int PropVariantClear(ref Value v);

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnum
    { [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IList_ l); [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDev d); [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IDev d); }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IList_ { [PreserveSig] int GetCount(out int n); [PreserveSig] int Item(int i, out IDev d); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDev { [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); [PreserveSig] int OpenPropertyStore(int mode, out IStore s); [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id); [PreserveSig] int GetState(out int s); }
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IStore { [PreserveSig] int GetCount(out int n); [PreserveSig] int GetAt(int i, out Key k); [PreserveSig] int GetValue(ref Key k, out Value v); }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IVol
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr n); [PreserveSig] int UnregisterControlChangeNotify(IntPtr n); [PreserveSig] int GetChannelCount(out uint n);
        [PreserveSig] int SetMasterVolumeLevel(float db, ref Guid g); [PreserveSig] int SetMasterVolumeLevelScalar(float v, ref Guid g); [PreserveSig] int GetMasterVolumeLevel(out float db); [PreserveSig] int GetMasterVolumeLevelScalar(out float v);
        [PreserveSig] int SetChannelVolumeLevel(uint c, float db, ref Guid g); [PreserveSig] int SetChannelVolumeLevelScalar(uint c, float v, ref Guid g); [PreserveSig] int GetChannelVolumeLevel(uint c, out float db); [PreserveSig] int GetChannelVolumeLevelScalar(uint c, out float v);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid g); [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
    }
    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISessions { [PreserveSig] int GetAudioSessionControl(IntPtr g, int f, out IntPtr c); [PreserveSig] int GetSimpleAudioVolume(IntPtr g, int f, out IntPtr v); [PreserveSig] int GetSessionEnumerator(out ISessionList l); }
    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISessionList { [PreserveSig] int GetCount(out int n); [PreserveSig] int GetSession(int i, [MarshalAs(UnmanagedType.IUnknown)] out object s); }
    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISession
    {
        [PreserveSig] int GetState(out int s); [PreserveSig] int GetDisplayName(out IntPtr n); [PreserveSig] int SetDisplayName(IntPtr n, IntPtr g); [PreserveSig] int GetIconPath(out IntPtr p); [PreserveSig] int SetIconPath(IntPtr p, IntPtr g);
        [PreserveSig] int GetGroupingParam(out Guid g); [PreserveSig] int SetGroupingParam(IntPtr a, IntPtr g); [PreserveSig] int RegisterAudioSessionNotification(IntPtr n); [PreserveSig] int UnregisterAudioSessionNotification(IntPtr n);
        [PreserveSig] int GetSessionIdentifier(out IntPtr p); [PreserveSig] int GetSessionInstanceIdentifier(out IntPtr p); [PreserveSig] int GetProcessId(out int pid);
    }
    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimple { [PreserveSig] int SetMasterVolume(float v, ref Guid g); [PreserveSig] int GetMasterVolume(out float v); [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid g); [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m); }
    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicy
    {
        [PreserveSig] int A(); [PreserveSig] int B(); [PreserveSig] int C(); [PreserveSig] int D(); [PreserveSig] int E(); [PreserveSig] int F(); [PreserveSig] int G(); [PreserveSig] int H(); [PreserveSig] int I(); [PreserveSig] int J();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }
}
