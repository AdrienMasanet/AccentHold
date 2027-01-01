using AccentHold.Caret;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace AccentHold.Holding;

// A letter being held, from its press until its menu closes.
internal sealed class Hold(VIRTUAL_KEY key, Keystroke keystroke, string[] variants)
{
    private readonly CancellationTokenSource _end = new();

    public VIRTUAL_KEY Key { get; } = key;
    public Keystroke Keystroke { get; } = keystroke;
    public string[] Variants { get; } = variants;

    // Cancelled when the key is let go before the menu opens, or when something else interrupts the hold.
    public CancellationToken Ended => _end.Token;

    public bool IsOpen { get; set; }

    public int Selection { get; private set; } = -1;

    // Set once the application is known to have completed the letter by itself.
    public volatile bool HasSuggestion;

    // From nothing selected, the arrows enter the menu by the nearest end.
    public int MoveSelection(int step)
    {
        var count = Variants.Length;
        Selection = Selection < 0 ? (step > 0 ? 0 : count - 1) : (Selection + step + count) % count;
        return Selection;
    }

    public void End() => _end.Cancel();
}
