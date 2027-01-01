namespace AccentHold.Input;

internal interface IKeyboardState
{
    // Ctrl, Alt or a Windows key is down.
    bool IsShortcutHeld { get; }

    // The character a key press types right now, on the imposed layout or else on the one in use; null for none.
    char? CharacterOf(KeyEvent key, FixedLayout? imposed);
}
