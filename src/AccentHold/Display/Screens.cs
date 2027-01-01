using System.Drawing;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace AccentHold.Display;

// Monitors, windows and the pointer, all in physical pixels.
internal static class Screens
{
    // The layer of the desktop where applications have their windows.
    private const uint OrdinaryBand = 1;

    // The rectangle around every monitor.
    public static PixelRect Desktop
    {
        get
        {
            var x = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_XVIRTUALSCREEN);
            var y = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_YVIRTUALSCREEN);
            return new(x, y,
                x + PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXVIRTUALSCREEN),
                y + PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CYVIRTUALSCREEN));
        }
    }

    public static Point Pointer => PInvoke.GetCursorPos(out var p) ? p : default;

    // Touching the screen does away with the pointer too, but nobody meant to hide it.
    public static unsafe bool IsPointerHidden
    {
        get
        {
            var info = new CURSORINFO { cbSize = (uint)sizeof(CURSORINFO) };
            return PInvoke.GetCursorInfo(ref info) && (info.flags & (CURSORINFO_FLAGS.CURSOR_SHOWING | CURSORINFO_FLAGS.CURSOR_SUPPRESSED)) == 0;
        }
    }

    // 1.0 at 96 dpi, 2.0 on a 200 % display.
    public static double ScaleAt(int x, int y) => ScaleOf(MonitorAt(x, y));

    public static double ScaleOf(HWND window) => ScaleOf(MonitorOf(window));

    public static PixelRect WorkAreaAt(int x, int y) => InfoOf(MonitorAt(x, y)).rcWork;

    public static PixelRect MonitorAround(HWND window) => InfoOf(MonitorOf(window)).rcMonitor;

    public static PixelRect FrameOf(HWND window) => PInvoke.GetWindowRect(window, out var frame) ? frame : default(PixelRect);

    // The part of a window that is not off the edges of the desktop.
    public static PixelRect VisibleFrameOf(HWND window) => FrameOf(window).Intersect(Desktop);

    // The Start menu, Search and their like, when one is in front: they live above every other window, topmost included.
    public static PixelRect? ShellPanelInFront()
    {
        var window = PInvoke.GetForegroundWindow();
        try { return GetWindowBand(window, out var band) && band > OrdinaryBand ? FrameOf(window) : null; }
        catch (EntryPointNotFoundException) { return null; }
    }

    // Undocumented, yet the only way to tell; missing, it merely lets a panel cover the menu.
    [DllImport("user32.dll")]
    private static extern bool GetWindowBand(HWND window, out uint band);

    private static HMONITOR MonitorAt(int x, int y) =>
        PInvoke.MonitorFromPoint(new Point(x, y), MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);

    private static HMONITOR MonitorOf(HWND window) =>
        PInvoke.MonitorFromWindow(window, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);

    private static double ScaleOf(HMONITOR monitor) =>
        PInvoke.GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out var dpi, out _).Succeeded && dpi > 0 ? dpi / 96.0 : 1.0;

    private static MONITORINFO InfoOf(HMONITOR monitor)
    {
        var info = new MONITORINFO { cbSize = (uint)Marshal.SizeOf<MONITORINFO>() };
        PInvoke.GetMonitorInfo(monitor, ref info);
        return info;
    }
}
