using AccentHold.Caret;
using AccentHold.Display;
using AccentHold.UI;

namespace AccentHold.Tests;

[TestClass]
internal sealed class PopupPlacementTests
{
    private const int Width = 400, Height = 60;

    private static readonly PixelRect Screen = new(0, 0, 1920, 1040);

    private static PixelRect Place(PixelRect caret, bool isExact = true, PixelRect? workArea = null, PixelRect? panel = null, double scale = 1)
    {
        var (x, y) = PopupPlacement.Place(new Anchor(caret, isExact), Width, Height, scale, workArea ?? Screen, panel);
        return new PixelRect(x, y, x + Width, y + Height);
    }

    [TestMethod]
    public void The_menu_sits_right_above_the_letter()
    {
        var menu = Place(new PixelRect(500, 500, 501, 520));

        Assert.IsTrue(menu.Bottom is < 500 and > 485);
        Assert.IsTrue(menu.Left is < 500 and > 480);
    }

    [TestMethod]
    public void At_the_top_of_the_screen_it_goes_below_the_line()
    {
        var menu = Place(new PixelRect(500, 30, 501, 50));

        Assert.IsTrue(menu.Top is > 50 and < 65);
    }

    [TestMethod]
    [DataRow(1, 500)]
    [DataRow(1918, 500)]
    [DataRow(500, 1030)]
    [DataRow(1, 1)]
    public void It_never_leaves_the_screen(int x, int y) =>
        Assert.IsTrue(Screen.Contains(Place(new PixelRect(x, y, x + 1, y + 20))));

    [TestMethod]
    public void It_stays_on_a_screen_left_of_the_main_one()
    {
        var left = new PixelRect(-2560, -200, 0, 1240);

        Assert.IsTrue(left.Contains(Place(new PixelRect(-3, 500, -2, 520), workArea: left)));
    }

    [TestMethod]
    public void A_shell_panel_is_never_overlapped()
    {
        var panel = new PixelRect(600, 300, 1300, 1000);

        Assert.IsFalse(panel.Overlaps(Place(new PixelRect(700, 380, 701, 400), panel: panel)));
        // This one leaves no room above.
        var tall = new PixelRect(600, 20, 1300, 900);
        Assert.IsFalse(tall.Overlaps(Place(new PixelRect(700, 380, 701, 400), panel: tall)));
    }

    [TestMethod]
    public void Distances_follow_the_scale_of_the_screen()
    {
        var caret = new PixelRect(500, 500, 501, 540);

        Assert.AreEqual(2 * (500 - Place(caret).Bottom), 500 - Place(caret, scale: 2).Bottom);
    }
}
