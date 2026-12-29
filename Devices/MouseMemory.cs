using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Veletapp.Core;

namespace Veletapp.Devices;

/// <summary>One page of the profiles that Logitech mice store inside. Only the layout that is
/// publicly understood gets changed: steps of DPI and rate. Everything else goes back as read.</summary>
internal sealed class MousePage
{
    public int Sector; public byte[] Data = Array.Empty<byte>();

    /// <summary>The checksum Logitech uses (CRC-16/CCITT-FALSE), in the last two bytes.</summary>
    internal static ushort Crc(ReadOnlySpan<byte> d) { ushort c = 0xFFFF; foreach (byte b in d) { c ^= (ushort)(b << 8); for (int i = 0; i < 8; i++) c = (ushort)((c & 0x8000) != 0 ? c << 1 ^ 0x1021 : c << 1); } return c; }
    public bool Sound => Data.Length > 34 && Crc(Data.AsSpan(0, Data.Length - 2)) == (Data[^2] << 8 | Data[^1]);

    /// <summary>Newer mice (format 7: PRO X 2 and family): two rates, two places in the list, and each
    /// step with its two axes and its lift-off distance.</summary>
    public bool Newer => Data.Length > 34 && Data[0] is 0 or 3 or 5 or 6 or 1 or 2 or 4 && Data[1] <= 6 && Data[2] < 5 && Data[3] < 5 && Enumerable.Range(0, 5).All(i => Axis(i, 0) == Axis(i, 2) && Axis(i, 0) is 0 or >= 50 and <= 45000 && Data[8 + 5 * i] <= 2) && Axis(0, 0) != 0;
    private int Axis(int i, int at) => Data[4 + 5 * i + at] | Data[5 + 5 * i + at] << 8;
    public int[] Steps => Newer ? Enumerable.Range(0, 5).Select(i => Axis(i, 0)).Where(v => v != 0).ToArray() : Enumerable.Range(0, 5).Select(i => Data[3 + 2 * i] | Data[4 + 2 * i] << 8).Where(v => v is not (0 or 0xFFFF)).ToArray();
    public int Start => Newer ? Data[2] : Data[1];

    /// <summary>Whether the bytes really mean what we think in this model.</summary>
    public bool Understood => Sound && (Newer || Data[0] is 1 or 2 or 4 or 8) && Start < 5 && Steps.Length > Start && Steps.All(s => s is >= 50 and <= 45000);

    /// <summary>A copy with other steps (at most five), starting at one of them, and the rate as milliseconds.</summary>
    public MousePage With(IReadOnlyList<int> steps, int start, int rate)
    {
        var d = (byte[])Data.Clone();
        if (Newer)
        {
            // The rates stay as they are: which is for the cable and which for the air isn't documented.
            d[2] = (byte)start; if (d[3] >= steps.Count) d[3] = (byte)(steps.Count - 1);
            for (int i = 0; i < 5; i++) { int v = i < steps.Count ? steps[i] : 0; d[4 + 5 * i] = d[6 + 5 * i] = (byte)v; d[5 + 5 * i] = d[7 + 5 * i] = (byte)(v >> 8); }
            ushort k = Crc(d.AsSpan(0, d.Length - 2)); d[^2] = (byte)(k >> 8); d[^1] = (byte)k; return new MousePage { Sector = Sector, Data = d };
        }
        d[0] = (byte)Math.Clamp(1000 / Math.Clamp(rate, 125, 1000), 1, 8); d[1] = (byte)start; if (d[2] < 5 && d[2] >= steps.Count) d[2] = (byte)(steps.Count - 1);
        for (int i = 0; i < 5; i++) { int v = i < steps.Count ? steps[i] : 0; d[3 + 2 * i] = (byte)v; d[4 + 2 * i] = (byte)(v >> 8); }
        ushort c = Crc(d.AsSpan(0, d.Length - 2)); d[^2] = (byte)(c >> 8); d[^1] = (byte)c;
        return new MousePage { Sector = Sector, Data = d };
    }
}

internal sealed partial class LogitechDevice
{
    /// <summary>Reads the stored profiles. Changes nothing.</summary>
    public (string Info, List<MousePage> Pages) ReadMemory()
    {
        var pages = new List<MousePage>(); if (CallFeature(0x8100, 0) is not { } a) return ("sin memoria", pages);
        int size = a[7] << 8 | a[8]; string info = $"tipo {a[0]:X2}, formato {a[1]:X2}, macros {a[2]:X2}, perfiles {a[3]}, botones {a[5]}, páginas {a[6]}, tamaño {size}";
        if (size is < 64 or > 1024) return (info, pages);
        for (int i = 0; i < 5; i++)
        {
            if (CallFeature(0x8100, 5, 0, 0, 0, (byte)(i * 4)) is not { } h) break;
            int sector = h[0] << 8 | h[1]; if (sector is 0 or 0xFFFF) break;
            if (ReadPage(sector, size) is { } d) pages.Add(new MousePage { Sector = sector, Data = d });
        }
        return (info, pages);
    }

    private byte[]? ReadPage(int sector, int size)
    {
        var d = new byte[size];
        for (int o = 0; o < size; o += 16)
        {
            int at = Math.Min(o, size - 16);                       // the last piece overlaps the one before
            if (CallFeature(0x8100, 5, (byte)(sector >> 8), (byte)sector, (byte)(at >> 8), (byte)at) is not { } p || p.Length < 16) return null;
            Array.Copy(p, 0, d, at, 16);
        }
        return d;
    }

    /// <summary>Stores a page and reads it back to be sure.</summary>
    public bool WritePage(MousePage p)
    {
        int s = p.Sector, n = p.Data.Length; if (!p.Understood || s is 0 or >= 0x100) return false;      // 01xx is the factory copy
        if (CallFeature(0x8100, 6, (byte)(s >> 8), (byte)s, 0, 0, (byte)(n >> 8), (byte)n) is null) return false;
        for (int o = 0; o < n; o += 16) { var piece = new byte[16]; Array.Fill(piece, (byte)0xFF); Array.Copy(p.Data, o, piece, 0, Math.Min(16, n - o)); if (CallFeature(0x8100, 7, piece) is null) return false; }
        return CallFeature(0x8100, 8) is not null && ReadPage(s, n) is { } back && back.AsSpan().SequenceEqual(p.Data);
    }
}
