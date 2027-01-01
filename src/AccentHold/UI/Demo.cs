using System.Windows.Threading;
using AccentHold.Accents;
using AccentHold.Caret;
using AccentHold.Display;

namespace AccentHold.UI;

// Opens the menu here and there by itself, for a look at it without typing anything.
internal static class Demo
{
    private const string Letters = "eaouc";
    private const int StepMs = 750;

    public static void Run(AccentPopup popup, double scale, Action done)
    {
        var accents = new AccentTable();
        var centre = Screens.WorkAreaAt(0, 0);
        var step = 0;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(StepMs) };
        timer.Tick += (_, _) =>
        {
            var (index, isClosing) = (step / 2, step % 2 == 1);
            step++;
            if (isClosing) popup.Dismiss();
            else if (index == Letters.Length)
            {
                timer.Stop();
                done();
            }
            else
            {
                var x = centre.CenterX + (index % 2 == 0 ? -centre.Width / 8 : centre.Width / 8);
                popup.Open(new Anchor(new PixelRect(x, centre.CenterY, x + 1, centre.CenterY + 24), IsExact: true), accents.VariantsOf(Letters[index]), scale);
                popup.Select(1);
            }
        };
        timer.Start();
    }
}
