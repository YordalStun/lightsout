using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LightsOut.Platform;

/// <summary>
/// Copies what's on a screen straight from Windows, without showing anything. The overlay windows are
/// marked "exclude from capture", so the copy is the real desktop underneath, in full colour,
/// while the screens themselves stay dark.
/// </summary>
internal sealed class ScreenCapture
{
    byte[] _bgra = Array.Empty<byte>();

    public int Width { get; private set; }
    public int Height { get; private set; }

    /// <summary>Fills the internal buffer with the screen area (physical pixels). Safe to call off the UI thread.</summary>
    public unsafe bool Grab(Int32Rect r)
    {
        if (r.Width <= 0 || r.Height <= 0) return false;
        using var dpi = new Monitors.PerMonitorScope();   // copy real pixels, not a scaled-down view
        int size = r.Width * r.Height * 4;
        if (_bgra.Length != size) _bgra = new byte[size];   // reused between grabs: no garbage at 4K every refresh
        Width = r.Width;
        Height = r.Height;

        IntPtr screen = Native.GetDC(IntPtr.Zero), mem = IntPtr.Zero, bmp = IntPtr.Zero, old = IntPtr.Zero;
        try
        {
            mem = Native.CreateCompatibleDC(screen);
            bmp = Native.CreateCompatibleBitmap(screen, r.Width, r.Height);
            old = Native.SelectObject(mem, bmp);
            if (!Native.BitBlt(mem, 0, 0, r.Width, r.Height, screen, r.X, r.Y, Native.SRCCOPY | Native.CAPTUREBLT)) return false;
            Native.SelectObject(mem, old);
            old = IntPtr.Zero;
            var info = new Native.BITMAPINFOHEADER
            {
                biSize = 40, biWidth = r.Width, biHeight = -r.Height, biPlanes = 1, biBitCount = 32, biCompression = 0,
            };
            fixed (byte* p = _bgra)
                return Native.GetDIBits(mem, bmp, 0, (uint)r.Height, p, ref info, 0) == r.Height;
        }
        finally
        {
            if (old != IntPtr.Zero) Native.SelectObject(mem, old);
            if (bmp != IntPtr.Zero) Native.DeleteObject(bmp);
            if (mem != IntPtr.Zero) Native.DeleteDC(mem);
            Native.ReleaseDC(IntPtr.Zero, screen);
        }
    }

    /// <summary>Full-colour copy of the last grab, for the AI.</summary>
    public BitmapSource ToColour()
    {
        var bs = BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Bgr32, null, _bgra, Width * 4);
        bs.Freeze();
        return bs;
    }

    /// <summary>Optionally shrinks the copy so no side is larger than maxSide (for faster AI checks).</summary>
    public static BitmapSource Shrink(BitmapSource src, int maxSide)
    {
        double k = Math.Min(1.0, maxSide / (double)Math.Max(src.PixelWidth, src.PixelHeight));
        if (k >= 1) return src;
        var t = new TransformedBitmap(src, new ScaleTransform(k, k));
        t.Freeze();
        return t;
    }

    /// <summary>
    /// Soft grey "e-ink" version of the last grab, written into the given bitmap's pixel buffer.
    /// Done in one pass over the bytes, so a 4K screen takes a few milliseconds.
    /// </summary>
    public void WriteEInk(byte[] gray)
    {
        int n = Width * Height;
        var src = _bgra;
        for (int i = 0, j = 0; i < n; i++, j += 4)
        {
            int y = (src[j] * 29 + src[j + 1] * 150 + src[j + 2] * 77) >> 8;
            // lift the blacks and soften the whites a little, like e-ink paper
            gray[i] = (byte)(24 + ((y * 200) >> 8));
        }
    }

    public void WriteColour(byte[] bgra) => Buffer.BlockCopy(_bgra, 0, bgra, 0, Width * Height * 4);
}
