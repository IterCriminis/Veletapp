using System;
using System.Runtime.InteropServices;
using System.Threading;
using Veletapp.Core;

namespace Veletapp.Devices;

/// <summary>Gives the mouse's extra buttons another job. It is done in Windows, so nothing is written
/// in the mouse and it stops with Veletapp. The hook only exists while some button is reassigned.</summary>
internal sealed class MouseButtons : IDisposable
{
    public const int Middle = 1, Back = 2, Forward = 3, TiltLeft = 4, TiltRight = 5;
    public static readonly (int Id, string Name)[] All = { (Middle, "Rueda (pulsar)"), (Back, "Lateral trasero"), (Forward, "Lateral delantero"), (TiltLeft, "Rueda hacia la izquierda"), (TiltRight, "Rueda hacia la derecha") };

    private readonly Func<int, bool> _taken; private readonly Action<int, bool> _act; private Thread? _thread; private uint _id; private readonly Proc _proc; private volatile int _held;

    /// <param name="taken">Whether a button is reassigned. Must be quick: Windows waits for it.</param>
    public MouseButtons(Func<int, bool> taken, Action<int, bool> act) { _taken = taken; _act = act; _proc = Hook; }

    public void Enable(bool on)
    {
        if (on == _thread is not null) return;
        if (!on) { PostThreadMessageW(_id, 0x12, 0, 0); _thread!.Join(1000); _thread = null; return; }
        using var ready = new ManualResetEventSlim();
        _thread = new Thread(() =>
        {
            _id = GetCurrentThreadId(); PeekMessageW(out _, 0, 0, 0, 0);
            nint h = SetWindowsHookExW(14, _proc, GetModuleHandleW(null), 0); ready.Set();
            if (h == 0) { Log.Write("[Ratón] Windows no permite reasignar botones"); return; }
            while (GetMessageW(out _, 0, 0, 0) > 0) { }
            UnhookWindowsHookEx(h);
        }) { IsBackground = true, Name = "Veletapp botones", Priority = ThreadPriority.Highest };
        _thread.Start(); ready.Wait(2000);
    }

    private nint Hook(int code, nint w, nint l)
    {
        if (code >= 0)
        {
            int data = Marshal.ReadInt32(l, 8) >> 16, flags = Marshal.ReadInt32(l, 12); int b = 0; bool down = false, up = false;
            switch ((int)w)
            {
                case 0x207: b = Middle; down = true; break;
                case 0x208: b = Middle; up = true; break;
                case 0x20B: b = data == 1 ? Back : Forward; down = true; break;
                case 0x20C: b = data == 1 ? Back : Forward; up = true; break;
                case 0x20E: b = data < 0 ? TiltLeft : TiltRight; down = up = true; break;
            }
            if (b != 0 && (flags & 1) == 0)                                  // not one that a program made up
            {
                // The release goes the way of its press, whatever changed in between.
                bool mine = down ? _taken(b) : (_held & 1 << b) != 0;
                if (mine)
                {
                    if (down) { _held |= 1 << b; _act(b, true); }
                    if (up) { _held &= ~(1 << b); _act(b, false); }
                    return 1;
                }
            }
        }
        return CallNextHookEx(0, code, w, l);
    }

    public void Dispose() => Enable(false);

    private delegate nint Proc(int code, nint w, nint l);
    [StructLayout(LayoutKind.Sequential)] private struct Msg { public nint H; public uint M; public nint W, L; public uint T; public int X, Y; public uint P; }
    [DllImport("user32.dll", SetLastError = true)] private static extern nint SetWindowsHookExW(int id, Proc p, nint mod, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(nint h);
    [DllImport("user32.dll")] private static extern nint CallNextHookEx(nint h, int code, nint w, nint l);
    [DllImport("user32.dll")] private static extern int GetMessageW(out Msg m, nint h, uint a, uint b);
    [DllImport("user32.dll")] private static extern bool PeekMessageW(out Msg m, nint h, uint a, uint b, uint r);
    [DllImport("user32.dll")] private static extern bool PostThreadMessageW(uint t, uint m, nint w, nint l);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandleW(string? n);
}
