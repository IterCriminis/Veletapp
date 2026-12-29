using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Veletapp.Core;

/// <summary>Keeps a password in the settings file so that only this Windows user can read it.</summary>
internal static class Secret
{
    public static string Seal(string s) => s.Length == 0 ? "" : Convert.ToBase64String(Run(Encoding.UTF8.GetBytes(s), true));
    public static string Open(string s) { if (s.Length == 0) return ""; try { return Encoding.UTF8.GetString(Run(Convert.FromBase64String(s), false)); } catch (Exception ex) { Log.Write("[Contraseña] no se puede leer: " + ex.Message); return ""; } }

    private static byte[] Run(byte[] data, bool seal)
    {
        var h = GCHandle.Alloc(data, GCHandleType.Pinned);
        try
        {
            var i = new Blob { Size = data.Length, Data = h.AddrOfPinnedObject() };
            if (!(seal ? CryptProtectData(ref i, null, 0, 0, 0, 1, out var o) : CryptUnprotectData(ref i, 0, 0, 0, 0, 1, out o))) throw new InvalidOperationException("Windows " + Marshal.GetLastWin32Error());
            var r = new byte[o.Size]; Marshal.Copy(o.Data, r, 0, r.Length); LocalFree(o.Data); return r;
        }
        finally { h.Free(); }
    }
    [StructLayout(LayoutKind.Sequential)] private struct Blob { public int Size; public nint Data; }
    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool CryptProtectData(ref Blob i, string? d, nint e, nint r, nint p, int f, out Blob o);
    [DllImport("crypt32.dll", SetLastError = true)] private static extern bool CryptUnprotectData(ref Blob i, nint d, nint e, nint r, nint p, int f, out Blob o);
    [DllImport("kernel32.dll")] private static extern nint LocalFree(nint p);
}
