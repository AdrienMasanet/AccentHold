using System.Drawing;
using AccentHold.Display;

namespace AccentHold.Caret;

// What was learnt from the letters typed in a window about the way it shows its caret.
internal sealed record CaretHabits
{
    // Enough of the screen to follow a line of text, wherever it wraps.
    private const int LinesToWatch = 6;

    // As many pixels as can be copied in one go without anyone noticing.
    private const int EasyPixels = 2_000_000;

    // Once so many letters in a row went unseen, only one in as many is still looked for.
    private const int Patience = 8;

    // The caret it reports is the one on screen, so its word is enough.
    public bool IsTrusted { get; init; }

    // Text has been edited in this window before.
    public bool TakesText { get; init; }

    // Where the caret was last found, and the pointer then: typing is likely to go on there until either moves.
    public PixelRect? LastCaret { get; init; }
    public Point Pointer { get; init; }

    // A key has moved the caret since.
    public bool HasJumped { get; init; }

    // Letters in a row that did not show where they were looked for.
    public int Misses { get; init; }

    // The part of the screen to compare before and after the next letter; empty when there is no need or no point.
    public PixelRect AreaToWatch(WindowView view)
    {
        if (IsTrusted || view.Frame.IsEmpty || (Misses > Patience && Misses % Patience != 0)) return default;
        if (LastCaret is { } caret && view.Pointer == Pointer && !HasJumped && Misses == 0)
            return Band(view.Frame, caret.CenterY, LinesToWatch * caret.Height);
        if (TakesText) return view.Frame;
        if (view.IsImmersive) return default;

        // Most likely near the pointer; failing that, each letter is looked for further up, then from the bottom.
        var height = EasyPixels / view.Frame.Width;
        var climb = Misses * (height * 3 / 4) % view.Frame.Height;
        var y = Math.Clamp(view.Pointer.Y, view.Frame.Top, view.Frame.Bottom) - climb;
        return Band(view.Frame, y < view.Frame.Top ? y + view.Frame.Height : y, height);
    }

    private static PixelRect Band(PixelRect frame, int y, int height)
    {
        if (height >= frame.Height) return frame;
        var top = Math.Clamp(y - height / 2, frame.Top, frame.Bottom - height);
        return frame with { Top = top, Bottom = top + height };
    }
}
