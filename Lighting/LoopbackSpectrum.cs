using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Veletapp.Lighting;

/// <summary>Listens to whatever the default output device is playing (WASAPI loopback; the
/// microphone is never opened) and keeps the latest spectrum. Follows a change of default device.
/// Audio is analysed in memory and discarded.</summary>
internal sealed class LoopbackSpectrum : ISpectrumSource
{
    private readonly int _bands; private readonly Action<string> _log;
    private readonly ManualResetEventSlim _stop = new(false);
    private volatile float[] _latest;

    public LoopbackSpectrum(int bands, Action<string> log)
    {
        _bands = bands; _log = log; _latest = new float[bands];
        new Thread(Run) { IsBackground = true, Name = "Veletapp musica" }.Start();
    }

    public void Read(float[] bands) => Array.Copy(_latest, bands, Math.Min(bands.Length, _bands));
    public void Dispose() => _stop.Set();

    private void Run()
    {
        string lastError = "";
        while (!_stop.IsSet)
        {
            try { Listen(); lastError = ""; }
            catch (Exception ex)
            {
                if (ex.Message != lastError) _log("[Music] capture unavailable, retrying: " + (lastError = ex.Message));
            }
            _latest = new float[_bands];
            _stop.Wait(1500);
        }
    }

    /// <summary>One capture session. Returns when stopped or when the default device changed.</summary>
    private void Listen()
    {
        object? en = null, dev = null, cli = null, cap = null; IntPtr fmt = IntPtr.Zero;
        try
        {
            en = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"), true)!)!;
            var e = (IMMDeviceEnumerator)en;
            Check(e.GetDefaultAudioEndpoint(0, 1, out var d)); dev = d;
            string id = IdOf(d);
            var iid = typeof(IAudioClient).GUID;
            Check(d.Activate(ref iid, 23, IntPtr.Zero, out cli));
            var client = (IAudioClient)cli;
            Check(client.GetMixFormat(out fmt));
            int tag = (ushort)Marshal.ReadInt16(fmt, 0), ch = Marshal.ReadInt16(fmt, 2), rate = Marshal.ReadInt32(fmt, 4),
                block = Marshal.ReadInt16(fmt, 12), bits = Marshal.ReadInt16(fmt, 14);
            if (tag == 0xFFFE) tag = Marshal.ReadInt32(fmt, 24);          // EXTENSIBLE: SubFormat.Data1
            bool isFloat = tag == 3 && bits == 32;
            if (!isFloat && !(tag == 1 && bits is 16 or 32)) throw new NotSupportedException($"mix format {tag}/{bits} bit");
            Check(client.Initialize(0, 0x00020000 /* LOOPBACK */, 2_000_000 /* 200 ms */, 0, fmt, IntPtr.Zero));
            iid = typeof(IAudioCaptureClient).GUID;
            Check(client.GetService(ref iid, out cap));
            var capture = (IAudioCaptureClient)cap;
            Check(client.Start());
            _log($"[Music] listening: {rate} Hz, {ch} ch, {bits} bit{(isFloat ? " float" : "")}");

            var fft = new SpectrumAnalyzer(rate, _bands);
            var clock = Stopwatch.StartNew(); double last = 0, lastData = 0, lastDevCheck = 0;
            var buf = Array.Empty<byte>();
            while (!_stop.Wait(20))
            {
                double now = clock.Elapsed.TotalSeconds;
                Check(capture.GetNextPacketSize(out uint next));
                while (next > 0)
                {
                    Check(capture.GetBuffer(out IntPtr data, out uint frames, out uint flags, out _, out _));
                    int bytes = (int)frames * block; bool silent = (flags & 2) != 0;
                    if (!silent) { if (buf.Length < bytes) buf = new byte[bytes]; Marshal.Copy(data, buf, 0, bytes); }
                    Check(capture.ReleaseBuffer(frames));
                    for (int f = 0; f < frames; f++)
                    {
                        float s = 0;
                        if (!silent)
                            for (int c = 0, p = f * block; c < ch; c++, p += bits / 8)
                                s += isFloat ? BitConverter.ToSingle(buf, p)
                                   : bits == 16 ? BitConverter.ToInt16(buf, p) / 32768f : BitConverter.ToInt32(buf, p) / 2147483648f;
                        fft.Add(s / Math.Max(1, ch));
                    }
                    lastData = now;
                    Check(capture.GetNextPacketSize(out next));
                }
                // Nothing playing = no packets at all, not silent ones: feed the silence ourselves.
                if (now - lastData > 0.15) for (int i = 0; i < 1024; i++) fft.Add(0);

                var b = new float[_bands]; fft.Compute(b, now - last); last = now; _latest = b;

                if (now - lastDevCheck > 2)
                {
                    lastDevCheck = now;
                    Check(e.GetDefaultAudioEndpoint(0, 1, out var cur));
                    bool same = IdOf(cur) == id;
                    if (!ReferenceEquals(cur, dev)) Free(cur);
                    if (!same) { _log("[Music] default output changed, following it"); break; }
                }
            }
            client.Stop();
        }
        finally
        {
            if (fmt != IntPtr.Zero) Marshal.FreeCoTaskMem(fmt);
            Free(cap); Free(cli); Free(dev); Free(en);
        }
    }

    private static void Free(object? o) { if (o is not null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); }
    private static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }
    private static string IdOf(IMMDevice d)
    {
        Check(d.GetId(out IntPtr p));
        try { return Marshal.PtrToStringUni(p) ?? ""; } finally { Marshal.FreeCoTaskMem(p); }
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
    }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        [PreserveSig] int OpenPropertyStore(int access, out IntPtr store);
        [PreserveSig] int GetId(out IntPtr id);
    }
    [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClient
    {
        [PreserveSig] int Initialize(int shareMode, int flags, long bufferDuration, long periodicity, IntPtr format, IntPtr session);
        [PreserveSig] int GetBufferSize(out uint frames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out uint padding);
        [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, IntPtr closest);
        [PreserveSig] int GetMixFormat(out IntPtr format);
        [PreserveSig] int GetDevicePeriod(out long def, out long min);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr h);
        [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    }
    [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong devPos, out ulong qpcPos);
        [PreserveSig] int ReleaseBuffer(uint frames);
        [PreserveSig] int GetNextPacketSize(out uint frames);
    }
}
