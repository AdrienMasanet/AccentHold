using System.Drawing;
using AccentHold.Caret;
using AccentHold.Display;

namespace AccentHold.Tests;

[TestClass]
public class CaretHabitsTests
{
    private static readonly PixelRect Large = new(0, 0, 3840, 2088);
    private static readonly PixelRect Small = new(100, 100, 1300, 900);
    private static readonly CaretHabits Unknown = new();

    [TestMethod]
    public void A_window_of_ordinary_size_is_watched_whole() =>
        Assert.AreEqual(Small, Unknown.AreaToWatch(new WindowView(Small, new Point(200, 200), IsImmersive: false)));

    [TestMethod]
    [DataRow(0)]
    [DataRow(1000)]
    [DataRow(2087)]
    [DataRow(-500)]
    [DataRow(9999)]
    public void A_large_window_is_first_watched_around_the_pointer(int y)
    {
        var area = Unknown.AreaToWatch(new WindowView(Large, new Point(10, y), IsImmersive: false));

        Assert.IsTrue(Large.Contains(area) && area.Width == Large.Width && area.Width * area.Height <= 2_000_000, $"{area}");
        Assert.IsTrue(Math.Clamp(y, Large.Top, Large.Bottom) is var line && area.Top <= line && line <= area.Bottom, $"{area}");
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1000)]
    [DataRow(2087)]
    public void Letters_that_do_not_show_are_looked_for_all_over_a_large_window(int y)
    {
        var view = new WindowView(Large, new Point(10, y), IsImmersive: false);
        var areas = Enumerable.Range(0, 9).Select(misses => (Unknown with { Misses = misses }).AreaToWatch(view)).ToList();

        for (var line = Large.Top; line < Large.Bottom - 40; line += 20)
            Assert.IsTrue(areas.Exists(area => area.Top <= line && line + 40 <= area.Bottom), $"line {line} is never watched");
    }

    [TestMethod]
    public void After_many_misses_few_letters_are_looked_for_but_still_in_different_places()
    {
        var view = new WindowView(Large, new Point(10, 1000), IsImmersive: false);
        var areas = Enumerable.Range(9, 40).Select(misses => (Unknown with { Misses = misses }).AreaToWatch(view)).ToList();

        Assert.AreEqual(5, areas.Count(area => !area.IsEmpty));
        Assert.AreEqual(5, areas.Where(area => !area.IsEmpty).Distinct().Count());
    }

    [TestMethod]
    public void Games_and_films_are_left_alone_unless_they_took_text_before()
    {
        var view = new WindowView(Large, new Point(10, 10), IsImmersive: true);

        Assert.IsTrue(Unknown.AreaToWatch(view).IsEmpty);
        Assert.AreEqual(Large, (Unknown with { TakesText = true }).AreaToWatch(view));
    }

    [TestMethod]
    public void A_trusted_application_is_not_watched() =>
        Assert.IsTrue((Unknown with { IsTrusted = true }).AreaToWatch(new WindowView(Small, default, IsImmersive: false)).IsEmpty);

    [TestMethod]
    public void Typing_on_only_takes_the_surroundings_of_the_last_caret()
    {
        var pointer = new Point(500, 500);
        var typing = new CaretHabits { TakesText = true, LastCaret = new PixelRect(300, 700, 302, 740), Pointer = pointer };
        var here = new WindowView(Large, pointer, IsImmersive: false);

        var area = typing.AreaToWatch(here);
        Assert.IsTrue(area.Height is > 80 and < 400 && area.Top < 660 && area.Bottom > 780, $"{area}");

        // As soon as the caret may be anywhere else, so may the letter.
        Assert.AreEqual(Large, typing.AreaToWatch(here with { Pointer = new Point(500, 501) }));
        Assert.AreEqual(Large, (typing with { HasJumped = true }).AreaToWatch(here));
        Assert.AreEqual(Large, (typing with { Misses = 1 }).AreaToWatch(here));
    }
}
