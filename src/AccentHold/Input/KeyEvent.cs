using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace AccentHold.Input;

// One press, repeat or release of a key; the time is in milliseconds since Windows started.
internal readonly record struct KeyEvent(VIRTUAL_KEY Key, uint ScanCode, bool IsDown, uint Time);
