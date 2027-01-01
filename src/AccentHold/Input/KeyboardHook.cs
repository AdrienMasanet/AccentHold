using Windows.Win32;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace AccentHold.Input;

// Reports every key pressed, repeated or released; the handler returns true to keep a key from the application.
internal sealed class KeyboardHook(Func<KeyEvent, bool> handler) : IDisposable
{
    private readonly LowLevelHook _hook = new(WINDOWS_HOOK_ID.WH_KEYBOARD_LL, (message, data) => OnEvent(message, data, handler));

    public void Install() => _hook.Install();

    private static unsafe bool OnEvent(uint message, nint data, Func<KeyEvent, bool> handler)
    {
        var key = *(KBDLLHOOKSTRUCT*)data;
        // Keys from remapping tools and on-screen keyboards count; our own and ready-made characters do not.
        if (key.dwExtraInfo == TextInjector.Signature || key.vkCode == (uint)VIRTUAL_KEY.VK_PACKET) return false;
        return handler(new KeyEvent((VIRTUAL_KEY)key.vkCode, key.scanCode, message is PInvoke.WM_KEYDOWN or PInvoke.WM_SYSKEYDOWN, key.time));
    }

    public void Dispose() => _hook.Dispose();
}
