using System.Runtime.CompilerServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace AccentHold.Display;

// A picture of part of the screen, held in memory only while it is compared and never written anywhere.
internal sealed unsafe class ScreenImage : IDisposable
{
    private HBITMAP _bitmap;
    private readonly uint* _pixels;

    public PixelRect Area { get; }

    public ReadOnlySpan<uint> Pixels => new(_pixels, _bitmap.IsNull ? 0 : Area.Width * Area.Height);

    private ScreenImage(PixelRect area, HBITMAP bitmap, uint* pixels)
    {
        (Area, _bitmap) = (area, bitmap);
        _pixels = pixels;
    }

    // Null when Windows refuses, as it does while the secure desktop is up.
    public static ScreenImage? Capture(PixelRect area)
    {
        if (area.IsEmpty) return null;
        var screen = PInvoke.GetDC(HWND.Null);
        var memory = PInvoke.CreateCompatibleDC(screen);
        try
        {
            var format = new BITMAPINFO();
            // A negative height asks for rows from top to bottom.
            format.bmiHeader = new BITMAPINFOHEADER
            {
                biSize = (uint)Unsafe.SizeOf<BITMAPINFOHEADER>(),
                biWidth = area.Width,
                biHeight = -area.Height,
                biPlanes = 1,
                biBitCount = 32,
            };
            void* pixels;
            var bitmap = PInvoke.CreateDIBSection(screen, &format, DIB_USAGE.DIB_RGB_COLORS, &pixels, HANDLE.Null, 0);
            if (bitmap.IsNull) return null;

            var previous = PInvoke.SelectObject(memory, bitmap);
            var copied = PInvoke.BitBlt(memory, 0, 0, area.Width, area.Height, screen, area.Left, area.Top, ROP_CODE.SRCCOPY);
            PInvoke.GdiFlush();
            PInvoke.SelectObject(memory, previous);
            if (copied) return new ScreenImage(area, bitmap, (uint*)pixels);
            PInvoke.DeleteObject(bitmap);
            return null;
        }
        finally
        {
            PInvoke.DeleteDC(memory);
            _ = PInvoke.ReleaseDC(HWND.Null, screen);
        }
    }

    // Whether two pictures show the same in a part of the screen they share.
    public bool Matches(ScreenImage other, PixelRect part)
    {
        for (var y = part.Top; y < part.Bottom; y++)
            if (!Row(y, part).SequenceEqual(other.Row(y, part))) return false;
        return true;
    }

    public uint[] Crop(PixelRect part)
    {
        var pixels = new uint[part.Width * part.Height];
        for (var y = 0; y < part.Height; y++) Row(part.Top + y, part).CopyTo(pixels.AsSpan(y * part.Width));
        return pixels;
    }

    private ReadOnlySpan<uint> Row(int y, PixelRect part) =>
        Pixels.Slice((y - Area.Top) * Area.Width + part.Left - Area.Left, part.Width);

    public void Dispose()
    {
        if (_bitmap.IsNull) return;
        PInvoke.DeleteObject(_bitmap);
        _bitmap = HBITMAP.Null;
        GC.SuppressFinalize(this);
    }

    ~ScreenImage() => Dispose();
}
