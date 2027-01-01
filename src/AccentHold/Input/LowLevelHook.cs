using System.ComponentModel;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace AccentHold.Input;

// Sees every event of one device before any application does; the handler returns true to keep an event from them.
internal sealed class LowLevelHook(WINDOWS_HOOK_ID kind, Func<uint, nint, bool> handler) : IDisposable
{
    private HOOKPROC? _procedure;
    private HHOOK _hook;

    // Windows silently drops a hook it once judged too slow, so installing again replaces whatever is left of it.
    public void Install()
    {
        var hook = PInvoke.SetWindowsHookEx(kind, _procedure ??= Procedure, PInvoke.GetModuleHandle(default(PCWSTR)), 0);
        if (hook.IsNull) throw new Win32Exception();
        Remove();
        _hook = hook;
    }

    public void Remove()
    {
        if (!_hook.IsNull) PInvoke.UnhookWindowsHookEx(_hook);
        _hook = default;
    }

    private LRESULT Procedure(int code, WPARAM message, LPARAM data) =>
        code >= 0 && IsHandled((uint)message.Value, data) ? (LRESULT)1 : PInvoke.CallNextHookEx(_hook, code, message, data);

    // Typing and clicking must go on whatever happens here.
    private bool IsHandled(uint message, nint data)
    {
        try { return handler(message, data); }
        catch (Exception error) { ErrorLog.Write(error); return false; }
    }

    public void Dispose() => Remove();
}
