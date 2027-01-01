using System.Diagnostics;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;

namespace AccentHold.Caret;

// Waits to the millisecond from a given start, where an ordinary sleep can be fifteen late.
internal sealed unsafe class PreciseTimer : IDisposable
{
    private const uint HighResolution = 0x2;
    private const uint AllAccess = 0x1F0003;

    private readonly long _start;
    private readonly ManualResetEvent _alarm = new(false);

    public PreciseTimer(long start)
    {
        _start = start;
        var timer = PInvoke.CreateWaitableTimerEx(null, null, HighResolution, AllAccess);
        // Windows 10 before 1803 only has the coarse kind.
        if (timer.IsInvalid) timer = PInvoke.CreateWaitableTimerEx(null, null, 0, AllAccess);
        _alarm.SafeWaitHandle.Dispose();
        _alarm.SafeWaitHandle = new SafeWaitHandle(timer.DangerousGetHandle(), ownsHandle: true);
        timer.SetHandleAsInvalid();
    }

    public double ElapsedMs => Stopwatch.GetElapsedTime(_start).TotalMilliseconds;

    // False when called off before the time came.
    public bool WaitUntil(double elapsedMs, CancellationToken stop = default)
    {
        var remaining = elapsedMs - ElapsedMs;
        if (stop.IsCancellationRequested || remaining <= 0) return !stop.IsCancellationRequested;
        // Negative means from now, in units of 100 ns.
        var due = (long)(-remaining * 10_000);
        PInvoke.SetWaitableTimer(_alarm.SafeWaitHandle, in due, 0, null, null, false);
        return WaitHandle.WaitAny([_alarm, stop.WaitHandle]) == 0;
    }

    public void Dispose() => _alarm.Dispose();
}
