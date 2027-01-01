using System.Collections.Concurrent;
using System.Diagnostics;
using AccentHold.Display;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace AccentHold.Caret;

// Finds where a letter just typed has landed, and learns from each one how to find the next.
internal sealed class CaretFinder : ICaretFinder
{
    // How long a letter may be held up to see how things stand without it; it usually takes a third of that at most.
    private const int LongestPauseMs = 30;
    private const int SuggestionPatienceMs = 500;

    // Past that many windows, all are forgotten: each is learnt again within a few letters.
    private const int MostWindows = 64;

    private readonly AccessibleText _text = new();
    private readonly ConcurrentDictionary<HWND, CaretHabits> _habits = new();

    public Keystroke Press(char letter)
    {
        var time = Stopwatch.GetTimestamp();
        var window = PInvoke.GetForegroundWindow();
        if (_habits.Count > MostWindows) _habits.Clear();
        var habits = _habits.GetOrAdd(window, static _ => new CaretHabits());

        var announced = AnnouncedCaret.ReadSystem();
        var caret = announced is not null ? Task.FromResult(announced) : Task.Run(AnnouncedCaret.ReadAccessible);
        var area = habits.AreaToWatch(WindowView.Of(window));
        var watch = area.IsEmpty ? Task.FromResult<ScreenWatch?>(null) : Task.Run(() => ScreenWatch.Start(area));
        // Fast applications take a letter in sooner than either is known, so the letter waits for both; a game never waits.
        if (habits.TakesText || !area.IsEmpty) Task.WaitAll([caret, watch], LongestPauseMs);
        return new Keystroke(letter, window, time, habits, caret, watch);
    }

    public Anchor? Find(Keystroke key, int delayMs, CancellationToken released)
    {
        using var search = new CaretSearch(key, _text);
        var anchor = search.Run(delayMs, released);
        Learn(key.Window, search.Learn);
        return anchor;
    }

    public bool IsSuggestionSelected(Keystroke key) => _text.Ask(key, SuggestionPatienceMs) is { HasSuggestion: true };

    public void OnCaretJump() => Learn(PInvoke.GetForegroundWindow(), habits => habits with { HasJumped = true, Misses = 0 });

    // Letters overlap when typed fast, so each adds its lesson to those the others left meanwhile.
    private void Learn(HWND window, Func<CaretHabits, CaretHabits> lesson) =>
        _habits.AddOrUpdate(window, _ => lesson(new CaretHabits()), (_, habits) => lesson(habits));
}
