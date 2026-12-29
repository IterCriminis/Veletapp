using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Veletapp.Keyboard;

/// <summary>Fits a picture to one of the keyboard's little screens.</summary>
internal static class Pictures
{
    /// <summary>Cropped to fill the size, never stretched.</summary>
    public static Bitmap Fit(Image src, int w, int h)
    {
        var b = new Bitmap(w, h, PixelFormat.Format24bppRgb); using var g = Graphics.FromImage(b);
        g.Clear(Color.Black); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        double k = Math.Max((double)w / src.Width, (double)h / src.Height); float sw = (float)(w / k), sh = (float)(h / k);
        g.DrawImage(src, new Rectangle(0, 0, w, h), (src.Width - sw) / 2, (src.Height - sh) / 2, sw, sh, GraphicsUnit.Pixel);
        return b;
    }

    public static byte[] ToPixels(Bitmap b)
    {
        var o = new byte[b.Width * b.Height * 2]; int n = 0;
        for (int y = 0; y < b.Height; y++) for (int x = 0; x < b.Width; x++) { int v = To565(b.GetPixel(x, y)); o[n++] = (byte)v; o[n++] = (byte)(v >> 8); }
        return o;
    }
    internal static int To565(Color c) => (c.R >> 3) << 11 | (c.G >> 2) << 5 | c.B >> 3;
}
