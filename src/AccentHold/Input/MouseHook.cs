using System.Drawing;
using Windows.Win32;
using Windows.Win32.UI.WindowsAndMessaging;

namespace AccentHold.Input;

// Reports clicks and wheel turns anywhere on screen, only while it is active; it never holds them back.
internal sealed class MouseHook(Action<Point> handler) : IDisposable
{
    private readonly LowLevelHook _hook = new(WINDOWS_HOOK_ID.WH_MOUSE_LL, (message, data) => OnEvent(message, data, handler));

    public bool IsActive
    {
        set
        {
            if (value) _hook.Install();
            else _hook.Remove();
        }
    }

    private static unsafe bool OnEvent(uint message, nint data, Action<Point> handler)
    {
        if (message is PInvoke.WM_LBUTTONDOWN or PInvoke.WM_RBUTTONDOWN or PInvoke.WM_MBUTTONDOWN or PInvoke.WM_XBUTTONDOWN
            or PInvoke.WM_MOUSEWHEEL or PInvoke.WM_MOUSEHWHEEL) handler(((MSLLHOOKSTRUCT*)data)->pt);
        return false;
    }

    public void Dispose() => _hook.Dispose();
}
