using System.Windows.Threading;

namespace AccentHold.Input;

// The thread that owns the hooks: every key typed on the machine waits for it, so nothing slow ever runs here.
internal sealed class InputThread : IDisposable
{
    private readonly Dispatcher _dispatcher;

    public InputThread()
    {
        using var ready = new ManualResetEventSlim();
        Dispatcher? dispatcher = null;
        var thread = new Thread(() =>
        {
            dispatcher = Dispatcher.CurrentDispatcher;
            dispatcher.UnhandledException += (_, failure) =>
            {
                ErrorLog.Write(failure.Exception);
                failure.Handled = true;
            };
            ready.Set();
            Dispatcher.Run();
        })
        { Name = "Input", IsBackground = true, Priority = ThreadPriority.Highest };
        thread.Start();
        ready.Wait();
        _dispatcher = dispatcher!;
    }

    public void Post(Action action) => _dispatcher.BeginInvoke(DispatcherPriority.Send, action);

    public void Run(Action action) => _dispatcher.Invoke(action, DispatcherPriority.Send);

    public void Dispose() => _dispatcher.InvokeShutdown();
}
