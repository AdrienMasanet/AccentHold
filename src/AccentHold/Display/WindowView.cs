using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace AccentHold.Display;

// How a window sits on screen at the moment a key goes down.
internal readonly record struct WindowView(PixelRect Frame, Point Pointer, bool IsImmersive)
{
    // Games and films fill the screen or hide the pointer; a window merely maximized may also cover a whole monitor.
    public static WindowView Of(HWND window)
    {
        var frame = Screens.VisibleFrameOf(window);
        var isFullScreen = frame.Contains(Screens.MonitorAround(window)) && !PInvoke.IsZoomed(window);
        return new(frame, Screens.Pointer, isFullScreen || Screens.IsPointerHidden);
    }
}
