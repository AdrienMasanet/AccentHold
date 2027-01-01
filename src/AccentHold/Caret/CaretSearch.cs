using AccentHold.Display;

namespace AccentHold.Caret;

// The search for one letter. The application is asked where its caret is; the screen, when in doubt, has the last word.
internal sealed class CaretSearch(Keystroke key, AccessibleText text) : IDisposable
{
    // By then an application has usually drawn the letter and moved its caret.
    private const int LandingMs = 70;
    private const int RetryMs = 30;

    // How much later than due the menu may open for the sake of a better place.
    private const int GraceMs = 200;

    // A window searched so many times in vain is taken for one that cannot be pictured.
    private const int LooksInVain = 2;

    // Taller than this, it is a paragraph rather than a caret.
    private const double TallestCaretDip = 200;

    // Height assumed for the line of an editor that says nothing of it.
    private const double UsualLineDip = 22;

    // How well a place is known, which tells how long to go on looking for a better one.
    private enum Grade { Nothing, Guess, Fair, Proven }

    private readonly record struct Finding(PixelRect Caret, Grade Grade, bool IsExact = true);

    private readonly PreciseTimer _timer = new(key.Time);
    private readonly CaretHabits _habits = key.Habits;
    private readonly PixelRect _frame = Screens.VisibleFrameOf(key.Window);
    private readonly double _scale = Screens.ScaleOf(key.Window);
    private readonly AnnouncedCaret.Reading? _before = key.Caret.Result;
    private readonly ScreenWatch? _watch = key.Watch.Result;

    private Finding? _best;
    private bool _hasLooked;

    // What the first look spotted, which is all there is to learn from when the key is let go before the second.
    private Finding? _glimpse;

    // What this letter teaches.
    private bool _isTrusted = key.Habits.IsTrusted;
    private bool _isVisible;
    private bool _takesText;

    public Anchor? Run(int delayMs, CancellationToken released)
    {
        // Even a key let go by then teaches something.
        _timer.WaitUntil(LandingMs);
        while (true)
        {
            // Of two equal findings, the later is the better informed.
            if (Locate(isHeld: !released.IsCancellationRequested) is { } found && !(found.Grade < _best?.Grade)) _best = found;
            var limit = _best?.Grade switch
            {
                Grade.Proven => 0,
                Grade.Fair or Grade.Nothing => delayMs,
                _ => delayMs + GraceMs,
            };
            if (_timer.ElapsedMs + RetryMs > limit || !_timer.WaitUntil(_timer.ElapsedMs + RetryMs, released)) break;
        }
        if (!_timer.WaitUntil(delayMs, released) || _best is not { Grade: > Grade.Nothing } place) return null;
        return new Anchor(place.IsExact ? Settled(place.Caret) : place.Caret, place.IsExact);
    }

    public CaretHabits Learn(CaretHabits habits)
    {
        var lesson = habits with
        {
            IsTrusted = _isTrusted,
            TakesText = habits.TakesText || _takesText,
            Misses = _isTrusted || _isVisible ? 0 : habits.Misses + 1,
        };
        return (_glimpse ?? _best) is { Grade: >= Grade.Fair } found
            ? lesson with { LastCaret = found.Caret, Pointer = Screens.Pointer, HasJumped = false }
            : lesson;
    }

    // Takes one look at everything there is to go by; null when that tells nothing yet.
    private Finding? Locate(bool isHeld)
    {
        var isFirstLook = !_hasLooked;
        (_hasLooked, _glimpse) = (true, null);
        var announced = AnnouncedCaret.Read();
        _takesText |= announced is not null;

        // A caret that followed the letter is most likely the right one, which one that merely showed up with it has yet to prove.
        var reported = announced is { } now && now.Caret != _before?.Caret && IsPlausible(now.Caret)
            ? Reported(now.Caret, otherwise: _before is null ? Grade.Guess : Grade.Fair) : (Finding?)null;
        if (reported is { Grade: Grade.Proven }) return reported;

        // Without any other sign that text is being edited, only a flawless sighting will do.
        var seen = _watch?.Look(_habits.LastCaret) is { Score: >= CaretDetector.Likely } sighting ? sighting : (ScreenWatch.Sighting?)null;
        var isExpected = announced is not null || (seen is not null && _habits.LastCaret is { } last && last.IsLevelWith(seen.Value.Caret));
        if (seen is { } caret && caret.Score >= (isExpected ? CaretDetector.Certain : CaretDetector.Flawless))
        {
            // A slow application may yet draw the letter at the caret it reports.
            if (caret.IsSettled) return Sighted(caret, reported is { Grade: Grade.Fair } ? Grade.Fair : Grade.Proven);
            // It may only be passing by, which the next look will tell before anything slower is asked.
            if (isFirstLook) _glimpse = Sighted(caret, Grade.Fair);
            if (isFirstLook) return reported;
        }
        if (reported is { Grade: Grade.Fair }) return reported;
        if (!isHeld)
        {
            _isTrusted &= announced is null;
            return isExpected && seen is not null ? Sighted(seen.Value, Grade.Fair) : null;
        }

        // Accessibility comes last: it is slower, and slows some browsers down for good once awake.
        var answer = text.Ask(key, RetryMs);
        _takesText |= answer is { IsEditable: true };
        if (answer is { IsProven: true, IsVisible: true, Caret: { } own } && IsPlausible(own)) return Reported(own, otherwise: Grade.Fair);
        _isTrusted = false;
        if (seen is { IsSettled: true } && (isExpected || answer is { IsEditable: true })) return Sighted(seen.Value, Grade.Fair);
        return Guess(announced, answer);
    }

    // A caret the application vouches for, checked against the screen if it was pictured.
    private Finding Reported(PixelRect caret, Grade otherwise)
    {
        if (_watch is null) return new Finding(caret, Grade.Proven);
        var isConfirmed = _watch.ShowsTextBeside(caret);
        _isVisible |= isConfirmed;
        _isTrusted = isConfirmed || (_watch.Area == _frame && _habits.Misses >= LooksInVain);
        return new Finding(caret, isConfirmed ? Grade.Proven : otherwise);
    }

    // A caret spotted on screen, which proves that the application reports none or the wrong one.
    private Finding Sighted(ScreenWatch.Sighting sighting, Grade grade)
    {
        _isVisible = _takesText = true;
        _isTrusted = false;
        return new Finding(sighting.Caret, grade);
    }

    private Finding? Guess(AnnouncedCaret.Reading? announced, AccessibleText.Answer? answer)
    {
        var shown = announced is { IsShown: true } a && IsPlausible(a.Caret) ? a.Caret : (PixelRect?)null;
        // Accessibility is silent, or late: what Windows knows is all there is.
        if (answer is not { } field) return shown is { } only ? new Finding(only, Grade.Guess) : null;
        if (!field.IsEditable) return new Finding(default, Grade.Nothing);

        // An editor drawn by the application itself, behind a field nobody sees.
        if (!field.IsVisible) return new Finding(_habits.LastCaret ?? LineIn(_frame), Grade.Guess, IsExact: false);
        if (field.Caret is { } unproven && IsPlausible(unproven)) return new Finding(unproven, Grade.Guess);
        if (shown is { } inside && field.Field.Contains(inside)) return new Finding(inside, Grade.Guess);
        return new Finding(LineIn(field.Field.Intersect(_frame)), Grade.Guess, IsExact: false);
    }

    private bool IsPlausible(PixelRect caret) => _frame.Contains(caret) && caret.Height <= TallestCaretDip * _scale;

    // A one-line field opens the menu at its start; in a taller one the pointer usually tells the line in use.
    private PixelRect LineIn(PixelRect field)
    {
        var line = (int)(UsualLineDip * _scale);
        if (field.Height <= 3 * line) return field with { Right = field.Left + 1 };
        var pointer = Screens.Pointer;
        var (x, y) = field.Contains(pointer.X, pointer.Y) ? (pointer.X, pointer.Y) : (field.Left + field.Width / 3, field.Top + field.Height / 3);
        return new PixelRect(x, y - line / 2, x + 1, y + line / 2);
    }

    // Some carets glide to their place, so the last word is what the application says when the menu opens.
    private PixelRect Settled(PixelRect caret) =>
        AnnouncedCaret.Read() is { } now && now.Caret.Overlaps(caret.Grow(caret.Height, caret.Height / 2)) && IsPlausible(now.Caret) ? now.Caret : caret;

    public void Dispose()
    {
        _timer.Dispose();
        _watch?.Dispose();
    }
}
