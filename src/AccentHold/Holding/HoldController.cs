using AccentHold.Caret;
using AccentHold.Configuration;
using AccentHold.Input;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace AccentHold.Holding;

// Turns a key that stays down into an accent menu. Runs entirely on the input thread, except for the search it starts.
internal sealed class HoldController(
    ICaretFinder finder, IAccentMenu menu, IKeyboardState keyboard, Func<Preferences> preferences,
    Action<int, string> replace, Action<Action> post)
{
    // Longer than Windows ever waits between two repeats: past that, a key-up was missed, as when the session locks.
    private const uint LongestRepeatMs = 1200;

    // What the application gets to know of a key while it stays down.
    private enum Fate { Delivered, PressOnly, Withheld }

    private readonly Dictionary<VIRTUAL_KEY, (Fate Fate, uint LastSeen)> _down = [];
    private Hold? _hold;
    private bool _isEnabled = true;

    // Raised when a menu opens or closes.
    public event Action<bool>? MenuToggled;

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            _isEnabled = value;
            Cancel();
        }
    }

    // Returns true to keep the event from the application.
    public bool OnKey(KeyEvent key)
    {
        if (!key.IsDown) return OnRelease(key.Key);

        // Other tools may swallow the press and leave the repeats, so repeats are told by what was seen here.
        var isRepeat = _down.TryGetValue(key.Key, out var known) && key.Time - known.LastSeen < LongestRepeatMs;
        var fate = isRepeat ? OnRepeat(key.Key, known.Fate) : OnPress(key);
        _down[key.Key] = (fate, key.Time);
        return fate == Fate.Withheld || (isRepeat && fate == Fate.PressOnly);
    }

    private bool OnRelease(VIRTUAL_KEY key)
    {
        _down.Remove(key, out var known);
        if (_hold is { IsOpen: false } && _hold.Key == key) Cancel();
        return known.Fate == Fate.Withheld;
    }

    private Fate OnRepeat(VIRTUAL_KEY key, Fate fate)
    {
        if (fate == Fate.Withheld && _hold is { IsOpen: true } && StepOf(key) is var step and not 0) menu.Select(_hold.MoveSelection(step));
        return fate;
    }

    private Fate OnPress(KeyEvent key)
    {
        if (IsNeutral(key.Key)) return Fate.Delivered;
        if (_hold is { IsOpen: true } hold && Serves(hold, key)) return Fate.Withheld;

        // Any other key closes the menu and types as usual.
        Cancel();
        return IsEnabled && TryBegin(key) ? Fate.PressOnly : Fate.Delivered;
    }

    // Keys that work the open menu.
    private bool Serves(Hold hold, KeyEvent key)
    {
        if (IndexOf(key) is { } index && index < hold.Variants.Length) Pick(hold, index);
        else if (StepOf(key.Key) is var step and not 0) menu.Select(hold.MoveSelection(step));
        else if (key.Key is VIRTUAL_KEY.VK_RETURN or VIRTUAL_KEY.VK_SPACE && hold.Selection >= 0) Pick(hold, hold.Selection);
        else if (key.Key == VIRTUAL_KEY.VK_ESCAPE) Cancel();
        else return false;
        return true;
    }

    private bool TryBegin(KeyEvent key)
    {
        var settings = preferences();
        if (keyboard.IsShortcutHeld || MovesCaret(key.Key))
        {
            finder.OnCaretJump();
            return false;
        }
        if (keyboard.CharacterOf(key, settings.Layout) is not { } letter) return false;
        var variants = settings.Accents.VariantsOf(letter);
        if (variants.Length == 0) return false;

        var hold = _hold = new Hold(key.Key, finder.Press(letter), variants);
        Task.Run(() =>
        {
            Anchor? anchor = null;
            try { anchor = finder.Find(hold.Keystroke, settings.HoldDelayMs, hold.Ended); }
            // The worst that may come of a failed search is a key that repeats.
            catch (Exception error) { ErrorLog.Write(error); }
            post(() => OnFound(hold, anchor));
        });
        return true;
    }

    private void OnFound(Hold hold, Anchor? anchor)
    {
        if (hold != _hold || hold.Ended.IsCancellationRequested) return;
        if (anchor is not { } place)
        {
            // Nothing to place a menu by: the key goes back to repeating.
            if (_down.TryGetValue(hold.Key, out var known)) _down[hold.Key] = known with { Fate = Fate.Delivered };
            Cancel();
            return;
        }
        hold.IsOpen = true;
        menu.Open(place, hold.Variants, preferences().Scale);
        MenuToggled?.Invoke(true);
        Task.Run(() => hold.HasSuggestion = finder.IsSuggestionSelected(hold.Keystroke));
    }

    public void OnPicked(int index)
    {
        if (_hold is { IsOpen: true } hold && index < hold.Variants.Length) Pick(hold, index);
    }

    public void OnMouse(int x, int y)
    {
        if (_hold is { IsOpen: true } && !menu.Covers(x, y)) Cancel();
    }

    public void OnForegroundChanged() => Cancel();

    // The first backspace over a suggestion only takes the suggestion away.
    private void Pick(Hold hold, int index)
    {
        replace(hold.HasSuggestion ? 2 : 1, hold.Variants[index]);
        Cancel();
    }

    private void Cancel()
    {
        if (_hold is not { } hold) return;
        _hold = null;
        hold.End();
        if (!hold.IsOpen) return;
        menu.Dismiss();
        MenuToggled?.Invoke(false);
    }

    // The digits sit in the same place on every keyboard, whatever they type there; the tenth is 0.
    private static int? IndexOf(KeyEvent key) => key.Key switch
    {
        >= VIRTUAL_KEY.VK_NUMPAD1 and <= VIRTUAL_KEY.VK_NUMPAD9 => key.Key - VIRTUAL_KEY.VK_NUMPAD1,
        VIRTUAL_KEY.VK_NUMPAD0 => 9,
        >= VIRTUAL_KEY.VK_1 and <= VIRTUAL_KEY.VK_9 => key.Key - VIRTUAL_KEY.VK_1,
        VIRTUAL_KEY.VK_0 => 9,
        _ => null,
    };

    private static int StepOf(VIRTUAL_KEY key) => key switch
    {
        VIRTUAL_KEY.VK_LEFT => -1,
        VIRTUAL_KEY.VK_RIGHT => 1,
        _ => 0,
    };

    // Keys after which the next letter lands somewhere else.
    private static bool MovesCaret(VIRTUAL_KEY key) => key is VIRTUAL_KEY.VK_RETURN or VIRTUAL_KEY.VK_TAB or VIRTUAL_KEY.VK_ESCAPE
        or (>= VIRTUAL_KEY.VK_PRIOR and <= VIRTUAL_KEY.VK_DOWN) or (>= VIRTUAL_KEY.VK_F1 and <= VIRTUAL_KEY.VK_F24);

    // Shift may be let go or pressed again at any time without meaning anything.
    private static bool IsNeutral(VIRTUAL_KEY key) => key is VIRTUAL_KEY.VK_SHIFT or VIRTUAL_KEY.VK_LSHIFT or VIRTUAL_KEY.VK_RSHIFT
        or VIRTUAL_KEY.VK_CAPITAL;
}
