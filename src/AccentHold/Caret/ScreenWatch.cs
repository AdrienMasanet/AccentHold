using AccentHold.Display;

namespace AccentHold.Caret;

// Watches a part of the screen while a letter lands on it: a picture before, a picture after, and what looks like a caret among the changes.
internal sealed class ScreenWatch : IDisposable
{
    private readonly ScreenImage _before;
    private readonly double _scale;
    private ScreenImage? _after;
    private List<CaretDetector.Match> _candidates = [];

    // Settled means that it stayed put from one look to the next, as nothing animated does.
    public readonly record struct Sighting(PixelRect Caret, int Score, bool IsSettled);

    public PixelRect Area => _before.Area;

    private ScreenWatch(ScreenImage before) => (_before, _scale) = (before, Screens.ScaleAt(before.Area.CenterX, before.Area.CenterY));

    // Null when there is nothing to watch, or when the screen cannot be read.
    public static ScreenWatch? Start(PixelRect area) => ScreenImage.Capture(area) is { } before ? new ScreenWatch(before) : null;

    // The caret that appeared or moved since the start, if one can be told from everything else that changed.
    public Sighting? Look(PixelRect? lastCaret)
    {
        var line = lastCaret?.CenterY;
        var still = StillThere();
        // A good candidate that stayed put saves another picture of the whole.
        if (CaretDetector.Best(still, line) is { Score: >= CaretDetector.Certain } settled) return new Sighting(settled.Bar, settled.Score, IsSettled: true);

        _after?.Dispose();
        _after = ScreenImage.Capture(Area);
        _candidates = _after is null ? [] : CaretDetector.Candidates(_before.Pixels, _after.Pixels, Area.Width, _scale)
            .ConvertAll(match => match with { Bar = match.Bar.Offset(Area.Left, Area.Top) });
        return CaretDetector.Best(_candidates, line) is { } best ? new Sighting(best.Bar, best.Score, still.Exists(match => match.Bar == best.Bar)) : null;
    }

    // Whether the letter shows by now right beside a caret known from elsewhere.
    public bool ShowsTextBeside(PixelRect caret)
    {
        if (!Area.Contains(caret)) return false;
        var part = caret.Grow(2 * caret.Height, 0).Intersect(Area);
        using var now = ScreenImage.Capture(part);
        return now is not null && CaretDetector.HasTextBeside(_before.Crop(part), now.Pixels, part.Width, caret.Offset(-part.Left, -part.Top));
    }

    // The candidates of the last look that nothing has changed since.
    private List<CaretDetector.Match> StillThere()
    {
        if (_after is not { } last || _candidates.Count == 0) return [];
        var part = _candidates.Aggregate(_candidates[0].Bar, (all, match) => all.Union(match.Bar)).Grow(1, 0);
        using var now = ScreenImage.Capture(part);
        return now is { } current ? _candidates.FindAll(match => last.Matches(current, match.Bar.Grow(1, 0))) : [];
    }

    public void Dispose()
    {
        _before.Dispose();
        _after?.Dispose();
    }
}
