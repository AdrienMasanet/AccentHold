using System.Drawing;
using System.Runtime.InteropServices;
using AccentHold.Display;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Accessibility;
using Windows.Win32.UI.WindowsAndMessaging;

namespace AccentHold.Caret;

// The caret an application declares to Windows; most do, if only for magnifiers and input methods.
internal static unsafe class AnnouncedCaret
{
    // Some toolkits announce a caret of a pixel or so: the place is right, the height is not.
    private const int SmallestHeight = 4;
    private const double UsualHeightDip = 20;

    // STATE_SYSTEM_INVISIBLE, as accessibility objects report it.
    private const int Invisible = 0x8000;

    // Shown is what the application claims: a hidden caret may still be accurate, a shown one may be stale.
    internal readonly record struct Reading(PixelRect Caret, bool IsShown);

    public static Reading? Read() => ReadSystem() ?? ReadAccessible();

    // The caret every classic application creates; reading it is quick enough for a keyboard hook.
    public static Reading? ReadSystem()
    {
        if (!TryGetFocus(0, out var info)) return null;
        // An embedded browser holds the focus from another thread, which has a caret of its own.
        if (info.hwndCaret.IsNull && !info.hwndFocus.IsNull
            && !TryGetFocus(PInvoke.GetWindowThreadProcessId(info.hwndFocus, null), out info)) return null;
        if (info.hwndCaret.IsNull) return null;
        var isShown = (info.flags & GUITHREADINFO_FLAGS.GUI_CARETBLINKING) != 0;
        return new Reading(ToScreen(info.hwndCaret, info.rcCaret), isShown);
    }

    // Browsers only declare theirs through the older accessibility interface, which takes a round trip.
    public static Reading? ReadAccessible()
    {
        if (!TryGetFocus(0, out var info)) return null;
        var window = info.hwndFocus.IsNull ? PInvoke.GetForegroundWindow() : info.hwndFocus;
        if (PInvoke.IsHungAppWindow(window)) return null;
        var type = typeof(IAccessible).GUID;
        if (PInvoke.AccessibleObjectFromWindow(window, unchecked((uint)OBJECT_IDENTIFIER.OBJID_CARET), &type, out var found).Failed
            || found is not IAccessible caret) return null;
        try
        {
            if (caret.get_accState(0) is int state && (state & Invisible) != 0) return null;
            caret.accLocation(out var left, out var top, out _, out var height, 0);
            return height <= 0 ? null : new Reading(Line(left, top, height), IsShown: true);
        }
        // Whoever answers here is another application, whose errors come in every kind.
        catch (Exception) { return null; }
        finally { Marshal.ReleaseComObject(found); }
    }

    private static bool TryGetFocus(uint thread, out GUITHREADINFO info)
    {
        info = new GUITHREADINFO { cbSize = (uint)sizeof(GUITHREADINFO) };
        return PInvoke.GetGUIThreadInfo(thread, ref info);
    }

    // A window Windows stretches for an application unaware of the display's scale counts in its own units.
    private static PixelRect ToScreen(HWND window, RECT caret)
    {
        var origin = default(Point);
        PInvoke.ClientToScreen(window, ref origin);
        var stretch = Screens.ScaleOf(window) * 96 / Math.Max(1, PInvoke.GetDpiForWindow(window));
        return Line(
            origin.X + (int)Math.Round(caret.left * stretch),
            origin.Y + (int)Math.Round(caret.top * stretch),
            (int)Math.Round((caret.bottom - caret.top) * stretch));
    }

    // Only the left edge matters, even for the block caret of overwrite mode.
    private static PixelRect Line(int left, int top, int height)
    {
        if (height < SmallestHeight) height = (int)(UsualHeightDip * Screens.ScaleAt(left, top));
        return new PixelRect(left, top, left + 1, top + height);
    }
}
