using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AccentHold.Core;

// Waits to the millisecond. Windows sleeps in ~15 ms steps by default, which is enough to
// blur a 180 ms delay, so the timer period is raised for the lifetime of the hold and the
// last stretch is spun out. Raising it costs a little power, hence the tight scoping.
internal sealed class PreciseClock : IDisposable
{
    // Below this, sleeping risks overshooting, so the remaining time is spun.
    private const int SpinThresholdMs = 2;

    [DllImport("winmm.dll")]
    private static extern uint timeBeginPeriod(uint uPeriod);

    [DllImport("winmm.dll")]
    private static extern uint timeEndPeriod(uint uPeriod);

    private readonly bool _raised;

    public PreciseClock() => _raised = timeBeginPeriod(1) == 0;

    public double ElapsedMsSince(long startTimestamp) =>
        (Stopwatch.GetTimestamp() - startTimestamp) * 1000.0 / Stopwatch.Frequency;

    public void WaitUntil(long startTimestamp, int delayMs)
    {
        while (true)
        {
            var remaining = delayMs - ElapsedMsSince(startTimestamp);
            if (remaining <= 0) return;
            if (remaining > SpinThresholdMs) Thread.Sleep((int)(remaining - SpinThresholdMs));
            else Thread.SpinWait(50);
        }
    }

    public void Dispose()
    {
        if (_raised) timeEndPeriod(1);
    }
}
