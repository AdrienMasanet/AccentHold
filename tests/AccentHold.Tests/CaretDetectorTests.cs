using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using AccentHold.Caret;
using AccentHold.Display;

namespace AccentHold.Tests;

[TestClass]
internal sealed class CaretDetectorTests
{
    // Pictures of editors that draw their own text, around a letter typed at the end of a line, inside a word or over a selection.
    [TestMethod]
    [DataRow("docs-e", 291, 540, 35)]
    [DataRow("docs-l", 299, 540, 35)]
    [DataRow("docs-a", 315, 540, 35)]
    [DataRow("docs-inside-c", 106, 197, 35)]
    [DataRow("docs-inside-a", 154, 197, 35)]
    [DataRow("docs-inside-e", 228, 197, 35)]
    [DataRow("docs-inside-l", 274, 197, 35)]
    [DataRow("docs-inside-i", 302, 197, 35)]
    [DataRow("docs-reflow", 201, 130, 35)]
    [DataRow("docs-misspelt", 575, 130, 35)]
    [DataRow("docs-on-stem", 259, 130, 35)]
    [DataRow("docs-selection-end", 232, 107, 35)]
    [DataRow("docs-selection-inside", 270, 107, 35)]
    [DataRow("docs-small-i", 585, 60, 18, 1.0)]
    [DataRow("docs-small-e", 397, 60, 18, 1.0)]
    [DataRow("slides-e", 1509, 506, 159)]
    [DataRow("slides-l", 1523, 506, 159)]
    [DataRow("slides-a", 1561, 506, 159)]
    [DataRow("slides-selection", 364, 87, 86)]
    [DataRow("slides-centred-t", 374, 87, 86)]
    [DataRow("slides-centred-u", 482, 87, 86)]
    [DataRow("blender-e", 159, 52, 36)]
    [DataRow("blender-a", 182, 52, 36)]
    [DataRow("page-small-i", 153, 100, 18, 1.0)]
    public void Finds_the_caret_of_real_editors(string recording, int x, int y, int height, double scale = 2)
    {
        var (before, width) = Load(recording + "-before");
        var (after, _) = Load(recording + "-after");

        var match = CaretDetector.Find(before, after, width, scale);

        Assert.IsNotNull(match);
        Assert.AreEqual(new PixelRect(x, y, x + 4, y + height), match.Value.Bar);
        Assert.IsGreaterThanOrEqualTo(CaretDetector.Likely, match.Value.Score);
        Assert.IsTrue(CaretDetector.HasTextBeside(before, after, width, match.Value.Bar));
    }

    // Pictures of what else may change in a window while a letter is held.
    [TestMethod]
    [DataRow("timers")]
    [DataRow("countdown")]
    [DataRow("player")]
    [DataRow("log")]
    [DataRow("popup")]
    [DataRow("table")]
    [DataRow("chart")]
    [DataRow("reflow")]
    public void Nothing_animated_is_a_flawless_caret(string recording)
    {
        var (before, width) = Load(recording + "-before");
        var (after, _) = Load(recording + "-after");

        Assert.IsLessThan(CaretDetector.Flawless, CaretDetector.Find(before, after, width, scale: 2)?.Score ?? 0);
    }

    [TestMethod]
    public void A_caret_moving_past_a_new_letter_is_flawless()
    {
        var screen = new Canvas();
        var before = screen.With(Caret(100));
        var after = screen.With(Letter(101), Caret(112));

        var match = Find(before, after);

        Assert.AreEqual(Caret(112), match?.Bar);
        Assert.IsGreaterThanOrEqualTo(CaretDetector.Flawless, match!.Value.Score);
    }

    [TestMethod]
    public void A_caret_caught_between_two_blinks_is_still_certain()
    {
        var screen = new Canvas();

        var match = Find(screen.With(), screen.With(Letter(101), Caret(112)));

        Assert.AreEqual(Caret(112), match?.Bar);
        Assert.IsGreaterThanOrEqualTo(CaretDetector.Certain, match!.Value.Score);
    }

    [TestMethod]
    public void A_letter_that_replaces_a_selection_is_flawless()
    {
        var screen = new Canvas();
        var selection = new PixelRect(90, 61, 101, 79);

        var match = Find(screen.With(selection), screen.With(Letter(90), Caret(101)));

        Assert.AreEqual(Caret(101), match?.Bar);
        Assert.IsGreaterThanOrEqualTo(CaretDetector.Flawless, match!.Value.Score);
    }

    [TestMethod]
    [DataRow(0xD7D7D7u, true)]
    [DataRow(0xF5F5F5u, false)]
    public void Only_what_the_eye_can_tell_apart_counts(uint ink, bool isSeen)
    {
        var screen = new Canvas(ink: ink);

        Assert.AreEqual(isSeen, Find(screen.With(Caret(100)), screen.With(Letter(101), Caret(112))) is not null);
    }

    // As in Windows' own text fields, whose caret lets the texture of the window show through.
    [TestMethod]
    public void A_caret_with_some_grain_is_found_whole()
    {
        var screen = new Canvas();
        var after = screen.With(Letter(101), Caret(112));
        for (var i = 0; i < after.Length; i += 7) after[i] ^= 0x030303;

        Assert.AreEqual(Caret(112), Find(screen.With(Caret(100)), after)?.Bar);
    }

    [TestMethod]
    public void Nothing_is_seen_where_nothing_changed()
    {
        var picture = new Canvas().With(Letter(101), Caret(112));

        Assert.IsNull(Find(picture, picture));
    }

    [TestMethod]
    public void A_caret_that_blinks_is_no_letter()
    {
        var screen = new Canvas();

        Assert.IsNull(Find(screen.With(), screen.With(Caret(112))));
        Assert.IsNull(Find(screen.With(Caret(112)), screen.With()));
    }

    [TestMethod]
    public void A_caret_wider_than_the_letter_is_found_whole()
    {
        var screen = new Canvas();
        var (old, now) = (new PixelRect(100, 60, 104, 80), new PixelRect(103, 60, 107, 80));

        Assert.AreEqual(now, Find(screen.With(old), screen.With(new PixelRect(101, 64, 102, 76), now))?.Bar);
    }

    [TestMethod]
    public void The_gap_between_two_letters_is_no_caret()
    {
        var screen = new Canvas();
        PixelRect Stem(int x) => new(x, 60, x + 2, 80);

        Assert.IsNull(Find(screen.With(new PixelRect(100, 60, 106, 80)), screen.With(Stem(100), Stem(104), new PixelRect(100, 58, 106, 60), new PixelRect(100, 80, 106, 82))));
    }

    // As in a media player, whose playhead slides without anything being typed.
    [TestMethod]
    public void A_bar_that_merely_slides_is_no_caret()
    {
        var screen = new Canvas();

        Assert.IsLessThan(CaretDetector.Likely, Find(screen.With(Caret(100)), screen.With(Caret(112)))?.Score ?? 0);
    }

    [TestMethod]
    public void A_frame_that_appears_is_no_caret()
    {
        var screen = new Canvas();
        var frame = new[] { new PixelRect(100, 60, 102, 90), new PixelRect(180, 60, 182, 90), new PixelRect(100, 60, 182, 62), new PixelRect(100, 88, 182, 90) };

        Assert.IsNull(Find(screen.With(), screen.With(frame)));
    }

    [TestMethod]
    public void A_window_that_changes_altogether_is_left_alone()
    {
        var after = new Canvas(background: 0xC0C0C0).With(Letter(101), Caret(112));

        Assert.IsNull(Find(new Canvas().With(), after));
    }

    [TestMethod]
    public void Of_two_carets_the_one_on_the_line_in_use_wins()
    {
        var screen = new Canvas();
        PixelRect Lower(PixelRect rect) => rect.Offset(0, 80) with { Bottom = rect.Bottom + 84 };
        var before = screen.With(Caret(100), Lower(Caret(100)));
        var after = screen.With(Letter(101), Caret(112), Lower(Letter(101)), Lower(Caret(112)));

        Assert.AreEqual(Caret(112), Find(before, after, line: Caret(112).CenterY)?.Bar);
        Assert.AreEqual(Lower(Caret(112)), Find(before, after, line: Lower(Caret(112)).CenterY)?.Bar);
    }

    private static PixelRect Caret(int x) => new(x, 60, x + 1, 80);

    private static PixelRect Letter(int x) => new(x + 1, 67, x + 8, 76);

    private static CaretDetector.Match? Find(uint[] before, uint[] after, int? line = null) =>
        CaretDetector.Find(before, after, Canvas.Width, scale: 1, line);

    private static (uint[] Pixels, int Width) Load(string recording)
    {
        using var bitmap = new Bitmap(Path.Combine(AppContext.BaseDirectory, "Recordings", recording + ".png"));
        var data = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        var pixels = new int[bitmap.Width * bitmap.Height];
        Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
        bitmap.UnlockBits(data);
        return (Array.ConvertAll(pixels, pixel => (uint)pixel & 0xFFFFFF), bitmap.Width);
    }

    // A blank page on which rectangles stand for text.
    private sealed class Canvas(uint background = 0xFFFFFF, uint ink = 0)
    {
        public const int Width = 300;
        private const int Height = 200;

        public uint[] With(params PixelRect[] shapes)
        {
            var pixels = new uint[Width * Height];
            Array.Fill(pixels, background);
            foreach (var shape in shapes)
                for (var y = shape.Top; y < shape.Bottom; y++) Array.Fill(pixels, ink, y * Width + shape.Left, shape.Width);
            return pixels;
        }
    }
}
