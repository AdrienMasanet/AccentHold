using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace AccentHold.Input;

// Tells which character a key types, by the layout in use in the application or by the one the user imposes.
internal sealed class KeyboardLayout : IKeyboardState
{
    // Leaves the application's pending accents alone (Windows 10 1607 and later).
    private const uint KeepKeyboardState = 0x4;

    // The keys after Tab, whose letters name a layout.
    private const uint FirstNamingKey = 0x10;
    private const int NamingKeys = 6;

    public bool IsShortcutHeld => IsDown(VIRTUAL_KEY.VK_CONTROL) || IsDown(VIRTUAL_KEY.VK_MENU)
        || IsDown(VIRTUAL_KEY.VK_LWIN) || IsDown(VIRTUAL_KEY.VK_RWIN);

    public char? CharacterOf(KeyEvent key, FixedLayout? imposed)
    {
        var shift = IsDown(VIRTUAL_KEY.VK_SHIFT);
        var caps = (PInvoke.GetKeyState((int)VIRTUAL_KEY.VK_CAPITAL) & 1) != 0;
        var layout = Current();
        var scanCode = key.ScanCode != 0 ? key.ScanCode
            : PInvoke.MapVirtualKeyEx((uint)key.Key, MAP_VIRTUAL_KEY_TYPE.MAPVK_VK_TO_VSC, layout);
        // The divide key of the numeric pad shares its scan code with another key.
        var known = key.Key == VIRTUAL_KEY.VK_DIVIDE ? null : imposed?.CharacterAt(scanCode, shift, caps);
        return known ?? CharacterOf((uint)key.Key, scanCode, shift, caps, layout);
    }

    // The name people give the layout in use, such as AZERTY.
    public static string CurrentName()
    {
        var layout = Current();
        var name = new char[NamingKeys];
        for (var i = 0; i < NamingKeys; i++)
        {
            var scanCode = FirstNamingKey + (uint)i;
            var key = PInvoke.MapVirtualKeyEx(scanCode, MAP_VIRTUAL_KEY_TYPE.MAPVK_VSC_TO_VK, layout);
            name[i] = CharacterOf(key, scanCode, shift: false, caps: false, layout) ?? ' ';
        }
        return new string(name).ToUpperInvariant();
    }

    private static unsafe char? CharacterOf(uint key, uint scanCode, bool shift, bool caps, HKL layout)
    {
        const int room = 8;
        var state = stackalloc byte[256];
        state[(int)VIRTUAL_KEY.VK_SHIFT] = (byte)(shift ? 0x80 : 0);
        state[(int)VIRTUAL_KEY.VK_CAPITAL] = (byte)(caps ? 0x01 : 0);
        var typed = stackalloc char[room];
        return PInvoke.ToUnicodeEx(key, scanCode, state, typed, room, KeepKeyboardState, layout) == 1 ? typed[0] : null;
    }

    // Asks for the state of the key itself, right even when its press went unseen here.
    private static bool IsDown(VIRTUAL_KEY key) => PInvoke.GetAsyncKeyState((int)key) < 0;

    // Every thread has its own layout: the one that counts belongs to the window being typed into.
    private static unsafe HKL Current()
    {
        var window = PInvoke.GetForegroundWindow();
        var info = new GUITHREADINFO { cbSize = (uint)sizeof(GUITHREADINFO) };
        if (PInvoke.GetGUIThreadInfo(0, ref info) && !info.hwndFocus.IsNull) window = info.hwndFocus;
        var layout = LayoutOf(window);
        // A console window claims to belong to its shell, which has no layout; its input method window does not lie.
        return layout.IsNull ? LayoutOf(PInvoke.ImmGetDefaultIMEWnd(window)) : layout;
    }

    private static unsafe HKL LayoutOf(HWND window) => PInvoke.GetKeyboardLayout(PInvoke.GetWindowThreadProcessId(window, null));
}
