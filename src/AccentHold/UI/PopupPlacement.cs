using AccentHold.Caret;
using AccentHold.Display;

namespace AccentHold.UI;

// Decides where the menu goes, in physical pixels; the size is that of the visible box, without its shadow.
internal static class PopupPlacement
{
    private const double GapDip = 7;

    // The menu starts slightly before the caret, above the letter it replaces.
    private const double LeadDip = 12;

    public static (int X, int Y) Place(Anchor anchor, int width, int height, double scale, PixelRect workArea, PixelRect? panel)
    {
        var gap = (int)(GapDip * scale);
        var room = workArea.Grow(-gap, -gap);
        var caret = anchor.Caret;

        // Above the line so that the text stays readable, below when there is no room.
        var x = anchor.IsExact ? caret.Left - (int)(LeadDip * scale) : caret.Left + gap;
        var y = caret.Top - gap - height;
        if (y < room.Top) y = caret.Bottom + gap;
        x = Math.Clamp(x, room.Left, Math.Max(room.Left, room.Right - width));
        y = Math.Clamp(y, room.Top, Math.Max(room.Top, room.Bottom - height));

        // No window can be drawn over the panels of the shell, so the menu steps out of their way.
        if (panel is { } p && p.Overlaps(new PixelRect(x, y, x + width, y + height)))
        {
            var (above, below) = (p.Top - gap - height, p.Bottom + gap);
            if (above >= room.Top) y = above;
            else if (below + height <= room.Bottom) y = below;
        }
        return (x, y);
    }
}
