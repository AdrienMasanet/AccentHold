using Windows.Win32.Foundation;

namespace AccentHold.Display;

// A rectangle in physical screen pixels.
internal readonly record struct PixelRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
    public int CenterX => (Left + Right) / 2;
    public int CenterY => (Top + Bottom) / 2;
    public bool IsEmpty => Width <= 0 || Height <= 0;

    public bool Contains(int x, int y) => x >= Left && x < Right && y >= Top && y < Bottom;

    public bool Contains(PixelRect other) =>
        other.Left >= Left && other.Right <= Right && other.Top >= Top && other.Bottom <= Bottom;

    public bool Overlaps(PixelRect other) =>
        other.Left < Right && other.Right > Left && other.Top < Bottom && other.Bottom > Top;

    // Whether both could belong to the same line of text.
    public bool IsLevelWith(PixelRect other) => other.Top < Bottom && other.Bottom > Top;

    public PixelRect Grow(int x, int y) => new(Left - x, Top - y, Right + x, Bottom + y);

    public PixelRect Offset(int x, int y) => new(Left + x, Top + y, Right + x, Bottom + y);

    public PixelRect Union(PixelRect other) => new(
        Math.Min(Left, other.Left), Math.Min(Top, other.Top), Math.Max(Right, other.Right), Math.Max(Bottom, other.Bottom));

    public PixelRect Intersect(PixelRect other) => new(
        Math.Max(Left, other.Left), Math.Max(Top, other.Top), Math.Min(Right, other.Right), Math.Min(Bottom, other.Bottom));

    public static implicit operator PixelRect(RECT r) => new(r.left, r.top, r.right, r.bottom);

    public override string ToString() => $"[{Left},{Top} {Width}x{Height}]";
}
