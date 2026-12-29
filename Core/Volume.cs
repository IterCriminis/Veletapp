using System;
using System.Runtime.InteropServices;

namespace Veletapp.Core;

/// <summary>Windows' main volume.</summary>
internal static class Volume
{
    /// <summary>0-100, or null when there is no output.</summary>
    public static int? Read()
    {
        object? e = null, d = null, v = null;
        try
        {
            e = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"), true)!)!;
            if (((IEnum)e).GetDefaultAudioEndpoint(0, 1, out var dev) < 0) return null;
            d = dev; var iid = typeof(IVolume).GUID;
            if (dev.Activate(ref iid, 23, IntPtr.Zero, out v) < 0) return null;
            var vol = (IVolume)v;
            if (vol.GetMute(out bool mute) >= 0 && mute) return 0;
            return vol.GetMasterVolumeLevelScalar(out float x) < 0 ? null : (int)Math.Round(x * 100);
        }
        catch { return null; }
        finally { foreach (var o in new[] { v, d, e }) if (o is not null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); }
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnum { [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IntPtr l); [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDev d); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDev { [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr n); [PreserveSig] int UnregisterControlChangeNotify(IntPtr n); [PreserveSig] int GetChannelCount(out uint n);
        [PreserveSig] int SetMasterVolumeLevel(float db, ref Guid ctx); [PreserveSig] int SetMasterVolumeLevelScalar(float v, ref Guid ctx);
        [PreserveSig] int GetMasterVolumeLevel(out float db); [PreserveSig] int GetMasterVolumeLevelScalar(out float v);
        [PreserveSig] int SetChannelVolumeLevel(uint c, float db, ref Guid ctx); [PreserveSig] int SetChannelVolumeLevelScalar(uint c, float v, ref Guid ctx);
        [PreserveSig] int GetChannelVolumeLevel(uint c, out float db); [PreserveSig] int GetChannelVolumeLevelScalar(uint c, out float v);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid ctx); [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
    }
}
