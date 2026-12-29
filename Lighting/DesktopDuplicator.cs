using System;
using System.Runtime.InteropServices;

namespace Veletapp.Lighting;

/// <summary>
/// Reads the primary monitor through DXGI Desktop Duplication: the picture the graphics card is
/// actually sending to the screen, so it also works for games GDI cannot see (exclusive
/// fullscreen, direct flip). The card itself shrinks it (mip levels), so only a tiny image is
/// copied back to memory.
///
/// <para>Raw COM calls by vtable slot: there is no DirectX binding here and six interfaces don't justify
/// one. Not thread-safe; create, use and dispose on one thread. Any failure throws
/// <see cref="COMException"/>; the owner drops this object, and tries a new one later.</para>
/// </summary>
internal sealed unsafe class DesktopDuplicator : IDisposable
{
    private const int WaitTimeout = unchecked((int)0x887A0027);

    private IntPtr _device, _context, _dupl, _mips, _staging;
    private int _level, _fullW, _fullH, _format;

    public int Width { get; private set; }
    public int Height { get; private set; }

    public DesktopDuplicator(IntPtr monitor)
    {
        IntPtr factory = IntPtr.Zero, adapter = IntPtr.Zero, output = IntPtr.Zero, output1 = IntPtr.Zero;
        try
        {
            var iid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");              // IDXGIFactory1
            Check(CreateDXGIFactory1(ref iid, out factory));
            for (uint a = 0; output == IntPtr.Zero; a++)
            {
                IntPtr ad; Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)Slot(factory, 12))(factory, a, &ad)); // EnumAdapters1
                for (uint o = 0; ; o++)
                {
                    IntPtr ou;                                                          // EnumOutputs
                    if (((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)Slot(ad, 7))(ad, o, &ou) < 0) break;
                    OutputDesc d; ((delegate* unmanaged[Stdcall]<IntPtr, OutputDesc*, int>)Slot(ou, 7))(ou, &d);
                    if (d.Monitor == monitor)
                    {
                        if (d.Rotation > 1) { Free(ref ou); Free(ref ad); throw new NotSupportedException("rotated monitor"); }
                        output = ou; break;
                    }
                    Free(ref ou);
                }
                if (output != IntPtr.Zero) adapter = ad; else Free(ref ad);
            }
            Check(D3D11CreateDevice(adapter, 0, IntPtr.Zero, 0, IntPtr.Zero, 0, 7, out _device, out _, out _context));
            iid = new Guid("00cddea8-939b-4b83-a340-a685226666cc");                  // IDXGIOutput1
            Check(Marshal.QueryInterface(output, ref iid, out output1));
            IntPtr dup; Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)Slot(output1, 22))(output1, _device, &dup)); // DuplicateOutput
            _dupl = dup;
        }
        catch { Dispose(); throw; }
        finally { Free(ref output1); Free(ref output); Free(ref adapter); Free(ref factory); }
    }

    /// <summary>The newest screen contents as BGRA without padding (<see cref="Width"/> x
    /// <see cref="Height"/>), or null when nothing was redrawn since the last call.</summary>
    public byte[]? TryGrab(int timeoutMs)
    {
        FrameInfo info; IntPtr res;
        int hr = ((delegate* unmanaged[Stdcall]<IntPtr, uint, FrameInfo*, IntPtr*, int>)Slot(_dupl, 8))(_dupl, (uint)timeoutMs, &info, &res); // AcquireNextFrame
        if (hr == WaitTimeout) return null;
        Check(hr);
        IntPtr tex = IntPtr.Zero;
        try
        {
            if (info.LastPresentTime == 0) return null;                              // only the mouse pointer moved
            var iid = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");              // ID3D11Texture2D
            Check(Marshal.QueryInterface(res, ref iid, out tex));
            TexDesc d; ((delegate* unmanaged[Stdcall]<IntPtr, TexDesc*, void>)Slot(tex, 10))(tex, &d);
            Prepare(d);
            // CopySubresourceRegion: whole frame into mip 0, then let the GPU halve it down.
            ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, uint, uint, uint, IntPtr, uint, IntPtr, void>)Slot(_context, 46))
                (_context, _mips, 0, 0, 0, 0, tex, 0, IntPtr.Zero);
            ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void>)Slot(_context, 54))(_context, _view);
            ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, uint, uint, uint, IntPtr, uint, IntPtr, void>)Slot(_context, 46))
                (_context, _staging, 0, 0, 0, 0, _mips, (uint)_level, IntPtr.Zero);
        }
        finally
        {
            Free(ref tex); Free(ref res);
            ((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(_dupl, 14))(_dupl);     // ReleaseFrame
        }

        Mapped m;
        Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, uint, uint, Mapped*, int>)Slot(_context, 14))(_context, _staging, 0, 1 /* read */, 0, &m));
        try
        {
            var px = new byte[Width * Height * 4];
            for (int y = 0; y < Height; y++) Marshal.Copy(m.Data + y * (int)m.RowPitch, px, y * Width * 4, Width * 4);
            if (_format is 28 or 29)                                                 // RGBA instead of BGRA
                for (int i = 0; i < px.Length; i += 4) (px[i], px[i + 2]) = (px[i + 2], px[i]);
            return px;
        }
        finally { ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, void>)Slot(_context, 15))(_context, _staging, 0); }
    }

    private IntPtr _view;

    /// <summary>(Re)creates the working textures when the screen size or format changes.</summary>
    private void Prepare(TexDesc src)
    {
        if (_mips != IntPtr.Zero && src.Width == _fullW && src.Height == _fullH && src.Format == _format) return;
        Free(ref _view); Free(ref _mips); Free(ref _staging);
        if (src.Format is not (87 or 91 or 28 or 29)) throw new NotSupportedException("screen format " + src.Format);
        _fullW = (int)src.Width; _fullH = (int)src.Height; _format = (int)src.Format;
        _level = 0;
        while (_fullW >> _level > 256) _level++;
        Width = Math.Max(1, _fullW >> _level); Height = Math.Max(1, _fullH >> _level);

        var d = new TexDesc
        {
            Width = src.Width, Height = src.Height, MipLevels = (uint)_level + 1, ArraySize = 1, Format = src.Format,
            SampleCount = 1, BindFlags = 8 | 32 /* shader resource + render target */, MiscFlags = 1 /* generate mips */,
        };
        IntPtr t; Check(((delegate* unmanaged[Stdcall]<IntPtr, TexDesc*, IntPtr, IntPtr*, int>)Slot(_device, 5))(_device, &d, IntPtr.Zero, &t));
        _mips = t;
        Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr*, int>)Slot(_device, 7))(_device, _mips, IntPtr.Zero, &t));
        _view = t;
        d = new TexDesc
        {
            Width = (uint)Width, Height = (uint)Height, MipLevels = 1, ArraySize = 1, Format = src.Format,
            SampleCount = 1, Usage = 3 /* staging */, CpuAccess = 0x20000 /* read */,
        };
        Check(((delegate* unmanaged[Stdcall]<IntPtr, TexDesc*, IntPtr, IntPtr*, int>)Slot(_device, 5))(_device, &d, IntPtr.Zero, &t));
        _staging = t;
    }

    public void Dispose()
    {
        Free(ref _view); Free(ref _mips); Free(ref _staging); Free(ref _dupl); Free(ref _context); Free(ref _device);
    }

    private static void* Slot(IntPtr o, int i) => (*(void***)o)[i];
    private static void Check(int hr) { if (hr < 0) throw new COMException($"DXGI 0x{hr:X8}", hr); }
    private static void Free(ref IntPtr p) { if (p != IntPtr.Zero) { Marshal.Release(p); p = IntPtr.Zero; } }

    [StructLayout(LayoutKind.Sequential)]
    private struct OutputDesc { public fixed char Name[32]; public int L, T, R, B, Attached, Rotation; public IntPtr Monitor; }
    [StructLayout(LayoutKind.Sequential)]
    private struct FrameInfo { public long LastPresentTime, LastMouseTime; public uint Frames; public int Coalesced, Masked, X, Y, Visible; public uint Meta, Shape; }
    [StructLayout(LayoutKind.Sequential)]
    private struct TexDesc { public uint Width, Height, MipLevels, ArraySize, Format, SampleCount, SampleQuality, Usage, BindFlags, CpuAccess, MiscFlags; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Mapped { public IntPtr Data; public uint RowPitch, DepthPitch; }

    [DllImport("dxgi.dll", ExactSpelling = true)] private static extern int CreateDXGIFactory1(ref Guid iid, out IntPtr factory);
    [DllImport("d3d11.dll", ExactSpelling = true)]
    private static extern int D3D11CreateDevice(IntPtr adapter, int driverType, IntPtr software, uint flags, IntPtr levels, uint levelCount,
        uint sdkVersion, out IntPtr device, out int level, out IntPtr context);
}
