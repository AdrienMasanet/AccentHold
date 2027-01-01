using AccentHold.Display;

namespace AccentHold.Caret;

// Spots the caret in what a keystroke changed on screen: an upright bar of one colour, beside the new letter and taller than any.
internal static class CaretDetector
{
    // Each clue alone can mislead, two together hardly ever do where a caret is expected; elsewhere it takes nearly all.
    public const int Likely = 3;
    public const int Certain = 5;
    public const int Flawless = 11;

    private const double MinHeightDip = 8;
    private const double MaxHeightDip = 160;

    // Past this share of changed pixels the window is playing something, not taking a letter.
    private const double MaxChangedShare = 0.35;

    // Colours closer than this, as in a soft shadow or in the grain that shows through a caret, are the same to the eye.
    private const int LeastContrast = 16;

    // Even the stem of a tall letter, whether beside a caret, beneath it or over its edge, leaves this much of its height free.
    private const double MinFreeShare = 0.35;

    internal readonly record struct Match(PixelRect Bar, int Score);

    // An unbroken stretch of one colour in one column, from its first changed pixel to its last.
    private readonly record struct Run(int X, int Top, int Bottom, uint Colour, int Changed)
    {
        public int Height => Bottom - Top;
    }

    // Neighbouring runs of the same extent; the colours are those of its outer columns, which may be smoothed.
    private readonly record struct Bar(PixelRect Rect, uint LeftColour, uint RightColour);

    // Compares two pictures of the same area; the line, when given, is where typing last happened.
    public static Match? Find(ReadOnlySpan<uint> before, ReadOnlySpan<uint> after, int width, double scale, int? line = null) =>
        Best(Candidates(before, after, width, scale), line);

    public static Match? Best(List<Match> candidates, int? line)
    {
        Match? best = null;
        foreach (var candidate in candidates)
        {
            var (isLetter, towers) = Compare(candidate, candidates);
            if (isLetter) continue;
            var match = towers ? candidate with { Score = candidate.Score + 3 } : candidate;
            if (best is not { } b || IsBetter(match, b, line)) best = match;
        }
        return best;
    }

    // Whether typing shows right beside a caret known from elsewhere.
    public static bool HasTextBeside(ReadOnlySpan<uint> before, ReadOnlySpan<uint> after, int width, PixelRect caret) =>
        new Pair(before, after, width).HasTextBeside(caret);

    public static List<Match> Candidates(ReadOnlySpan<uint> before, ReadOnlySpan<uint> after, int width, double scale)
    {
        var pictures = new Pair(before, after, width);
        var candidates = new List<Match>();
        foreach (var changed in Bars(pictures, Runs(pictures, (int)(MinHeightDip * scale), (int)(MaxHeightDip * scale))))
        {
            var bar = pictures.Whole(changed);
            if (pictures.HasCaretShape(bar) && pictures.HasTextBeside(bar.Rect)) candidates.Add(new Match(bar.Rect, pictures.Score(bar)));
        }
        return candidates;
    }

    // Letters pushed along by the new one pass for carets, but come in numbers; a caret is the only one of its height, and towers over its line.
    private static (bool IsLetter, bool Towers) Compare(Match match, List<Match> candidates)
    {
        var bar = match.Bar;
        var towers = false;
        foreach (var other in candidates)
        {
            if (other == match) continue;
            var (taller, shared) = (other.Bar.Height - bar.Height, Math.Min(bar.Bottom, other.Bar.Bottom) - Math.Max(bar.Top, other.Bar.Top));
            var isSister = Math.Abs(taller) <= 1 && other.Score >= match.Score - 3;
            var isUnderCaret = taller > 1 && other.Bar.Height <= 3 * bar.Height && shared == bar.Height && other.Score >= Math.Min(match.Score, Likely);
            if (isSister || isUnderCaret) return (true, false);
            towers |= taller < -1 && shared == other.Bar.Height;
        }
        return (false, towers);
    }

    private static bool IsBetter(Match a, Match b, int? line)
    {
        if (a.Score != b.Score) return a.Score > b.Score;
        if (line is { } y)
        {
            var (toA, toB) = (Math.Abs(a.Bar.CenterY - y), Math.Abs(b.Bar.CenterY - y));
            if (Math.Abs(toA - toB) > a.Bar.Height / 2) return toA < toB;
        }
        return a.Bar.Height > b.Bar.Height;
    }

    private static List<Run> Runs(Pair pictures, int minHeight, int maxHeight)
    {
        var width = pictures.Width;
        var runs = new List<Run>();
        var open = new Run[width];
        var allowed = (long)(MaxChangedShare * pictures.Before.Length);
        for (var y = 0; y < pictures.Height; y++)
        {
            var was = pictures.Before.Slice(y * width, width);
            var now = pictures.After.Slice(y * width, width);
            for (var x = was.CommonPrefixLength(now); x < width; x++, x += was[x..].CommonPrefixLength(now[x..]))
            {
                if (!Differ(was[x], now[x])) continue;
                if (allowed-- == 0) return [];
                var run = open[x];
                // A caret that lands on old ink of its own colour changes nothing there.
                if (run.Changed > 0 && !Differ(run.Colour, now[x]) && y - run.Top < maxHeight && pictures.IsFilled(x, run.Bottom, y, run.Colour))
                    open[x] = run with { Bottom = y + 1, Changed = run.Changed + 1 };
                else
                {
                    Close(run);
                    open[x] = new Run(x, y, y + 1, now[x], Changed: 1);
                }
            }
        }
        foreach (var run in open) Close(run);
        return runs;

        void Close(Run run)
        {
            if (run.Height >= minHeight && run.Height <= maxHeight && run.Changed >= MinFreeShare * run.Height) runs.Add(run);
        }
    }

    private static List<Bar> Bars(Pair pictures, List<Run> runs)
    {
        runs.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Top.CompareTo(b.Top));
        var bars = new List<Bar>();
        var firstOpen = 0;
        foreach (var run in runs)
        {
            if (pictures.GoesOn(run)) continue;
            // Bars that ended before the previous column can no longer grow.
            while (firstOpen < bars.Count && bars[firstOpen].Rect.Right < run.X) firstOpen++;
            var i = bars.FindIndex(firstOpen, bar => bar.Rect.Right == run.X
                && Math.Abs(bar.Rect.Top - run.Top) <= 1 && Math.Abs(bar.Rect.Bottom - run.Bottom) <= 1);
            if (i < 0) bars.Add(new Bar(new PixelRect(run.X, run.Top, run.X + 1, run.Bottom), run.Colour, run.Colour));
            else bars[i] = bars[i] with { Rect = bars[i].Rect with { Right = run.X + 1 }, RightColour = run.Colour };
        }
        return bars;
    }

    private static bool Differ(uint a, uint b)
    {
        for (var shift = 0; shift < 24; shift += 8)
            if (Math.Abs((int)(a >> shift & 0xFF) - (int)(b >> shift & 0xFF)) >= LeastContrast) return true;
        return false;
    }

    // The two pictures, and the questions asked about a candidate.
    private readonly ref struct Pair(ReadOnlySpan<uint> before, ReadOnlySpan<uint> after, int width)
    {
        public readonly ReadOnlySpan<uint> Before = before;
        public readonly ReadOnlySpan<uint> After = after;
        public readonly int Width = width;
        public readonly int Height = after.Length / width;

        private bool Changed(int x, int y) => Differ(Before[y * Width + x], After[y * Width + x]);

        public bool IsFilled(int x, int top, int bottom, uint colour)
        {
            for (var y = top; y < bottom; y++)
                if (Differ(After[y * Width + x], colour)) return false;
            return true;
        }

        // What a caret leaves behind, or uncovers of a longer line such as the grid of a table, goes on past its ends.
        public bool GoesOn(Run run) => (run.Top > 0 && !Differ(After[(run.Top - 1) * Width + run.X], run.Colour))
            || (run.Bottom < Height && !Differ(After[run.Bottom * Width + run.X], run.Colour));

        // A caret that moves by less than its width covers part of its old place, where nothing changed, and a letter may be drawn over its edge.
        public Bar Whole(Bar bar)
        {
            var (left, right) = (bar.Rect.Left, bar.Rect.Right);
            while (left > 0 && right - left <= bar.Rect.Height && Shows(After, left - 1, bar.Rect, bar.LeftColour)) left--;
            while (right < Width && right - left <= bar.Rect.Height && Shows(After, right, bar.Rect, bar.RightColour)) right++;
            return bar with { Rect = bar.Rect with { Left = left, Right = right } };
        }

        // Whether a column is part of a bar, of which it shows both ends and as much as any letter leaves free.
        private bool Shows(ReadOnlySpan<uint> picture, int x, PixelRect bar, uint colour)
        {
            if (Differ(picture[bar.Top * Width + x], colour) || Differ(picture[(bar.Bottom - 1) * Width + x], colour)) return false;
            var free = 0;
            for (var y = bar.Top; y < bar.Bottom; y++)
                if (!Differ(picture[y * Width + x], colour)) free++;
            return free >= MinFreeShare * bar.Height;
        }

        // Thin or block-shaped, and standing out on either side except where a letter touches it.
        public bool HasCaretShape(Bar bar)
        {
            var r = bar.Rect;
            if (r.Left < 1 || r.Right >= Width || r.Width > 0.8 * r.Height) return false;
            var (left, right) = (0, 0);
            for (var y = r.Top; y < r.Bottom; y++)
            {
                var standsOutLeft = Differ(After[y * Width + r.Left - 1], bar.LeftColour);
                var standsOutRight = Differ(After[y * Width + r.Right], bar.RightColour);
                // A frame, unlike a caret, turns a corner at its ends.
                if ((y == r.Top || y == r.Bottom - 1) && !(standsOutLeft && standsOutRight)) return false;
                if (standsOutLeft) left++;
                if (standsOutRight) right++;
            }
            return left >= MinFreeShare * r.Height && right >= MinFreeShare * r.Height;
        }

        // Something as tall as a letter changed right before it or, when the letter is the twin of the next, right after.
        public bool HasTextBeside(PixelRect bar) => Math.Max(RowsChanged(BeforeBar(bar)), RowsChanged(AfterBar(bar))) >= bar.Height / 4;

        public int Score(Bar bar)
        {
            var r = bar.Rect;
            var score = 0;
            // The letter shows on either side of the old caret where text is centred, and moves as a whole.
            var (left, right) = (BeforeBar(r), default(PixelRect));
            if (TwinOf(r) is { } twin)
            {
                (left, right) = (left with { Right = twin.Left }, r with { Left = twin.Right, Right = r.Left });
                var rows = Math.Max(RowsChanged(AfterBar(r)), Math.Max(RowsChanged(left), RowsChanged(right)));
                var isSelection = twin.Width > 2 * r.Width;
                if (rows >= r.Height / 4 || (isSelection && HasInk(twin))) score += 3;
                // A bar that merely slid, like the playhead of a player, leaves no letter behind it and pushes none along.
                else if (rows > 0 || !HasInk(twin)) return 0;
            }
            if (IsCapped(r)) score += 3;
            if (ComesFirst(r)) score += 3;
            if (FitsLine(left, r) && FitsLine(right, r)) score += 2;
            return score;
        }

        // Nothing moved right above nor right below: the bar stands alone.
        private bool IsCapped(PixelRect bar)
        {
            var above = new PixelRect(bar.Left - 1, bar.Top - 2, bar.Right + 1, bar.Top);
            var below = new PixelRect(bar.Left - 1, bar.Bottom, bar.Right + 1, bar.Bottom + 2);
            return above.Top >= 0 && below.Bottom <= Height && CountChanged(above) == 0 && CountChanged(below) == 0;
        }

        // Typing leaves what precedes it on the line alone, while letters pushed along follow others that moved too.
        private bool ComesFirst(PixelRect bar)
        {
            var end = BeforeBar(bar).Left;
            return CountChanged(bar with { Left = Math.Max(0, end - 10 * bar.Height), Right = end }, stopAt: 0) == 0;
        }

        // The caret a letter earlier, or the selection the letter replaces: upright, of one colour, and gone.
        private PixelRect? TwinOf(PixelRect bar)
        {
            // A selection may start or end a pixel away.
            var line = bar.Grow(0, -1);
            var right = bar.Left;
            while (right > BeforeBar(bar).Left && !IsGone(right - 1, line)) right--;
            if (right == BeforeBar(bar).Left) return null;
            var left = right - 1;
            while (left > 0 && IsGone(left - 1, line)) left--;
            return line with { Left = left, Right = right };
        }

        private bool IsGone(int x, PixelRect line)
        {
            // Where a letter lands on an empty place, that place is still empty at the top of the line.
            var colour = Before[line.Top * Width + x];
            if (!Changed(x, line.Top) || !Shows(Before, x, line, colour)) return false;
            var gone = 0;
            for (var y = line.Top; y < line.Bottom; y++)
                if (!Differ(Before[y * Width + x], colour) && Differ(After[y * Width + x], colour)) gone++;
            return gone >= MinFreeShare * line.Height;
        }

        private bool HasInk(PixelRect area)
        {
            for (var x = area.Left; x < area.Right; x++)
                if (!IsFilled(x, area.Top, area.Bottom, After[area.Top * Width + x])) return true;
            return false;
        }

        // The new letter keeps within the line and starts lower than the caret does; what frames, scrolls or counts does not.
        private bool FitsLine(PixelRect letter, PixelRect bar)
        {
            var margin = bar.Height / 2;
            var top = letter with { Bottom = bar.Top + bar.Height / 8 };
            var above = letter with { Top = Math.Max(0, bar.Top - margin), Bottom = Math.Max(0, bar.Top - 1) };
            var below = letter with { Top = Math.Min(Height, bar.Bottom + 1), Bottom = Math.Min(Height, bar.Bottom + margin) };
            var allowed = (above.Width * above.Height + below.Width * below.Height) / 20;
            return CountChanged(top, stopAt: 0) == 0 && CountChanged(above, allowed) + CountChanged(below, allowed) <= allowed;
        }

        // Room for the widest letter, measured in caret heights.
        private static int Reach(PixelRect bar) => bar.Height * 8 / 5;

        private static PixelRect BeforeBar(PixelRect bar) => bar with { Left = Math.Max(0, bar.Left - Reach(bar)), Right = bar.Left };

        private PixelRect AfterBar(PixelRect bar) => bar with { Left = bar.Right, Right = Math.Min(Width, bar.Right + Reach(bar)) };

        private int RowsChanged(PixelRect area)
        {
            var rows = 0;
            for (var y = area.Top; y < area.Bottom; y++)
                if (CountChanged(area with { Top = y, Bottom = y + 1 }, stopAt: 0) > 0) rows++;
            return rows;
        }

        private int CountChanged(PixelRect area, int stopAt = int.MaxValue)
        {
            var count = 0;
            for (var y = area.Top; y < area.Bottom; y++)
                for (var x = area.Left; x < area.Right; x++)
                    if (Changed(x, y) && ++count > stopAt) return count;
            return count;
        }
    }
}
