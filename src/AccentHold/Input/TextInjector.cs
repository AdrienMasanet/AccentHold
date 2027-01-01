using System.Runtime.CompilerServices;
using Windows.Win32;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace AccentHold.Input;

// Types on the user's behalf.
internal static class TextInjector
{
    // Marks our own keys, so that the keyboard hook lets them through.
    public const nuint Signature = 0xACC3A70;

    private const ushort BackspaceScanCode = 0x0E;

    // Takes back what was just typed and puts the replacement in its place, as one uninterrupted sequence.
    public static void Replace(int characters, string replacement)
    {
        var keys = new List<INPUT>();
        for (var i = 0; i < characters; i++) Tap(VIRTUAL_KEY.VK_BACK, BackspaceScanCode, 0);
        foreach (var character in replacement) Tap(0, character, KEYBD_EVENT_FLAGS.KEYEVENTF_UNICODE);
        PInvoke.SendInput(keys.ToArray(), Unsafe.SizeOf<INPUT>());

        void Tap(VIRTUAL_KEY key, ushort scanCode, KEYBD_EVENT_FLAGS flags)
        {
            keys.Add(Input(key, scanCode, flags));
            keys.Add(Input(key, scanCode, flags | KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP));
        }
    }

    private static INPUT Input(VIRTUAL_KEY key, ushort scanCode, KEYBD_EVENT_FLAGS flags)
    {
        var input = new INPUT { type = INPUT_TYPE.INPUT_KEYBOARD };
        input.Anonymous.ki = new KEYBDINPUT { wVk = key, wScan = scanCode, dwFlags = flags, dwExtraInfo = Signature };
        return input;
    }
}
