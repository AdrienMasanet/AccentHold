using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Accessibility;

namespace AccentHold.Input;

// Tells when another window comes to the front.
internal sealed class ForegroundWatcher : IDisposable
{
    private readonly WINEVENTPROC _procedure;
    private readonly HWINEVENTHOOK _hook;

    public ForegroundWatcher(Action changed)
    {
        _procedure = (_, _, _, _, _, _, _) =>
        {
            try { changed(); }
            catch (Exception error) { ErrorLog.Write(error); }
        };
        _hook = PInvoke.SetWinEventHook(PInvoke.EVENT_SYSTEM_FOREGROUND, PInvoke.EVENT_SYSTEM_FOREGROUND,
            HMODULE.Null, _procedure, 0, 0, PInvoke.WINEVENT_OUTOFCONTEXT | PInvoke.WINEVENT_SKIPOWNPROCESS);
    }

    public void Dispose() => PInvoke.UnhookWinEvent(_hook);
}
