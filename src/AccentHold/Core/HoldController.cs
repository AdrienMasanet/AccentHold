using System.Windows.Threading;
using AccentHold.UI;

namespace AccentHold.Core;

// Press-and-hold state machine; hook callbacks stay cheap, caret lookup runs on a worker, UI on the dispatcher.
internal sealed class HoldController : IDisposable
{
    private enum State { Idle, Priming, Suppressed, Popup }

    private readonly object _gate = new();
    private readonly Dispatcher _dispatcher;
    private readonly Func<AccentPopup> _popup;
    private readonly Settings _settings;
    private readonly KeyboardHook _keyboard = new();
    private readonly MouseHook _mouse = new();
    private readonly Native.WinEventProc _winEventProc;
    private nint _winEventHook;

    // Gap between attempts while the accessibility tree of a web app is still building.
    private const int LookupRetryMs = 12;
    // How long the search may run past the delay before the hold is abandoned.
    private const int GraceMs = 400;
    // Typing keeps the editor cached, so a hold never pays for the first lookup.
    private const int ResolveAheadIntervalMs = 400;

    private AccentTable _table;
    private State _state = State.Idle;
    private int _primeVk;
    private string[] _variants = [];
    private readonly byte[] _keyState = new byte[256];
    private readonly char[] _charBuf = new char[8];
    private int _selection = -1;
    private int _holdToken;
    private long _lastResolveAheadTicks;
    private readonly HashSet<int> _downKeys = [];
    private readonly HashSet<int> _swallowedDowns = [];

    public bool Enabled { get; set; } = true;

    public HoldController(Dispatcher dispatcher, Func<AccentPopup> popup, Settings settings)
    {
        _dispatcher = dispatcher;
        _popup = popup;
        _settings = settings;
        _table = new AccentTable(settings.Accents);
        _winEventProc = OnForegroundChanged;
        settings.Changed += () => { lock (_gate) _table = new AccentTable(_settings.Accents); };
    }

    public void Install()
    {
        _keyboard.Callback = OnKey;
        _mouse.ButtonDown = OnMouseDown;
        _keyboard.Install();
        _mouse.Install();
        _winEventHook = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND,
            0, _winEventProc, 0, 0, Native.WINEVENT_OUTOFCONTEXT);
    }

    private bool OnKey(int vk, bool isDown)
    {
        lock (_gate)
        {
            var wasDown = _downKeys.Contains(vk);
            if (isDown) _downKeys.Add(vk); else _downKeys.Remove(vk);
            if (!Enabled) return false;

            return _state switch
            {
                State.Idle => HandleIdle(vk, isDown),
                State.Priming => HandlePriming(vk, isDown),
                State.Suppressed => HandleSuppressed(vk, isDown),
                State.Popup => HandlePopup(vk, isDown, wasDown),
                _ => false,
            };
        }
    }

    // Idle: the first press of an accentable key types normally and starts the hold.
    private bool HandleIdle(int vk, bool isDown)
    {
        if (!isDown) return false;
        if (!TryGetCandidate(vk, out var variants))
        {
            ResolveAhead();
            return false;
        }
        _primeVk = vk;
        _variants = variants;
        _selection = -1;
        _state = State.Priming;
        var token = ++_holdToken;
        var startedAt = System.Diagnostics.Stopwatch.GetTimestamp();
        var delayMs = _settings.HoldDelayMs;
        var scale = _settings.Scale;
        // A failed hold must never take the app down: the worst outcome is no menu.
        Task.Run(() => { try { RunHold(token, startedAt, delayMs, variants, scale); } catch { } });
        return false;
    }

    // Ordinary typing keeps the editor resolved and cached; the lookup is only started, never awaited.
    private void ResolveAhead()
    {
        var now = Environment.TickCount64;
        if (now - _lastResolveAheadTicks < ResolveAheadIntervalMs) return;
        _lastResolveAheadTicks = now;
        try { CaretLocator.TryLocate(out _, out _, strict: true, timeoutMs: 0); } catch { }
    }

    // Priming: swallow the held key's auto-repeats until the timer fires or the key is released.
    private bool HandlePriming(int vk, bool isDown)
    {
        if (isDown && vk == _primeVk) return true;
        if (isDown) { CancelHold(); return HandleIdle(vk, isDown); }
        if (vk == _primeVk) CancelHold();
        return false;
    }

    // Suppressed: no caret was found; let the key repeat normally until released.
    private bool HandleSuppressed(int vk, bool isDown)
    {
        if (!isDown && vk == _primeVk) _state = State.Idle;
        else if (isDown && vk != _primeVk) { _state = State.Idle; return HandleIdle(vk, isDown); }
        return false;
    }

    private bool HandlePopup(int vk, bool isDown, bool wasDown)
    {
        if (!isDown) return _swallowedDowns.Remove(vk);
        if (vk == _primeVk && wasDown) return true;
        if (IsModifier(vk)) return false;

        var digit = DigitOf(vk);
        if (digit >= 1 && digit <= _variants.Length)
        {
            _swallowedDowns.Add(vk);
            Commit(digit - 1);
            return true;
        }

        switch (vk)
        {
            case Native.VK_LEFT:
                MoveSelection(-1);
                _swallowedDowns.Add(vk);
                return true;
            case Native.VK_RIGHT:
                MoveSelection(+1);
                _swallowedDowns.Add(vk);
                return true;
            case Native.VK_ESCAPE:
                Dismiss();
                _swallowedDowns.Add(vk);
                return true;
            case Native.VK_RETURN or Native.VK_SPACE when _selection >= 0:
                _swallowedDowns.Add(vk);
                Commit(_selection);
                return true;
        }

        // Any other key closes the popup and types normally (macOS behaviour).
        Dismiss();
        return HandleIdle(vk, isDown);
    }

    private void CancelHold()
    {
        _holdToken++;
        _state = State.Idle;
    }

    // One worker per hold: it searches while the delay runs, so the menu opens right on time.
    private void RunHold(int token, long startedAt, int delayMs, string[] variants, double scale)
    {
        using var clock = new PreciseClock();
        var found = false;
        Native.RECT rect = default;
        var isField = false;

        // Before the deadline only the focus counts; an exact caret ends the search, a bare field is kept in case one shows up.
        while (StillHolding(token) && clock.ElapsedMsSince(startedAt) < delayMs)
        {
            if (CaretLocator.TryLocate(out var r, out var onField, strict: true, MsLeft(clock, startedAt, delayMs), startedAt))
            {
                (found, rect, isField) = (true, r, onField);
                if (!onField) break;
            }
            Thread.Sleep(LookupRetryMs);
        }
        // The foreground cannot change during a hold, so the overlay check is paid before the deadline.
        Native.RECT? avoid = CaretLocator.TryGetShellOverlayRect(out var overlayRect) ? overlayRect : null;
        clock.WaitUntil(startedAt, delayMs);
        if (!StillHolding(token)) return;

        // Past the deadline the menu is already late, so another editor's caret will do.
        var graceEnd = delayMs + GraceMs;
        while (!found && StillHolding(token) && clock.ElapsedMsSince(startedAt) < graceEnd)
        {
            found = CaretLocator.TryLocate(out rect, out isField, strict: false, MsLeft(clock, startedAt, graceEnd), startedAt);
            if (!found) Thread.Sleep(LookupRetryMs);
        }

        lock (_gate)
        {
            if (token != _holdToken || _state != State.Priming) return;
            if (!found)
            {
                _state = _downKeys.Contains(_primeVk) ? State.Suppressed : State.Idle;
                return;
            }
            _state = State.Popup;
            _swallowedDowns.Clear();
            var r = rect;
            var approx = isField;
            _dispatcher.BeginInvoke(() => _popup().ShowAt(r, approx, variants, scale, avoid, OnOptionClicked));
        }
    }

    private static int MsLeft(PreciseClock clock, long startedAt, int endMs) =>
        Math.Max(0, endMs - (int)clock.ElapsedMsSince(startedAt));

    private bool StillHolding(int token)
    {
        lock (_gate) return token == _holdToken && _state == State.Priming && _downKeys.Contains(_primeVk);
    }

    private void MoveSelection(int delta)
    {
        var n = _variants.Length;
        _selection = _selection < 0
            ? (delta > 0 ? 0 : n - 1)
            : (_selection + delta + n) % n;
        var sel = _selection;
        _dispatcher.BeginInvoke(() => _popup().SetSelection(sel));
    }

    private void Commit(int index)
    {
        // Injected synchronously so the backspace lands before whatever the user types next.
        TextInjector.ReplaceLastChar(_variants[index]);
        _state = State.Idle;
        _dispatcher.BeginInvoke(() => _popup().HideNow());
    }

    private void Dismiss()
    {
        _state = State.Idle;
        _dispatcher.BeginInvoke(() => _popup().HideNow());
    }

    private void OnOptionClicked(int index)
    {
        lock (_gate)
        {
            if (_state == State.Popup && index >= 0 && index < _variants.Length) Commit(index);
        }
    }

    private void OnMouseDown(int x, int y)
    {
        lock (_gate)
        {
            switch (_state)
            {
                case State.Priming:
                    CancelHold();
                    break;
                case State.Popup:
                    var hit = Native.WindowFromPoint(new Native.POINT { X = x, Y = y });
                    if (hit != AccentPopup.InstanceHwnd) Dismiss();
                    break;
            }
        }
    }

    private void OnForegroundChanged(nint hook, uint evt, nint hwnd, int idObject, int idChild, uint tid, uint time)
    {
        // Never self-dismiss if the popup itself is what came to the foreground.
        if (hwnd == AccentPopup.InstanceHwnd) return;
        lock (_gate)
        {
            if (_state == State.Popup) Dismiss();
            else if (_state != State.Idle) CancelHold();
        }
        // Forget the previous app and wake the new one's lazily built accessibility tree before any hold.
        CaretLocator.Forget();
        Task.Run(CaretLocator.WarmUp);
    }

    // The character the key types on the foreground layout, shift and caps included, looked up in the table.
    private bool TryGetCandidate(int vk, out string[] variants)
    {
        variants = [];
        if (AnyDown(Native.VK_CONTROL, Native.VK_LCONTROL, Native.VK_RCONTROL,
                    Native.VK_MENU, Native.VK_LMENU, Native.VK_RMENU,
                    Native.VK_LWIN, Native.VK_RWIN)) return false;
        var layout = Native.GetForegroundKeyboardLayout();
        var scan = Native.MapVirtualKeyExW((uint)vk, Native.MAPVK_VK_TO_VSC, layout);
        Array.Clear(_keyState);
        if (AnyDown(Native.VK_SHIFT, Native.VK_LSHIFT, Native.VK_RSHIFT)) _keyState[Native.VK_SHIFT] = 0x80;
        if (Native.IsCapsLockOn()) _keyState[Native.VK_CAPITAL] = 0x01;
        var n = Native.ToUnicodeEx((uint)vk, scan, _keyState, _charBuf, _charBuf.Length,
            Native.TOUNICODE_NO_STATE_CHANGE, layout);
        // Exactly one produced char; dead keys (< 0) and multi-char results are rejected.
        return n == 1 && _table.TryGetVariants(_charBuf[0], out variants);
    }

    private bool AnyDown(params ReadOnlySpan<int> vks)
    {
        foreach (var vk in vks) if (_downKeys.Contains(vk)) return true;
        return false;
    }

    private static int DigitOf(int vk) => vk switch
    {
        >= 0x31 and <= 0x39 => vk - 0x30,
        > Native.VK_NUMPAD0 and <= Native.VK_NUMPAD0 + 9 => vk - Native.VK_NUMPAD0,
        _ => 0,
    };

    private static bool IsModifier(int vk) => vk is
        Native.VK_SHIFT or Native.VK_CONTROL or Native.VK_MENU or Native.VK_CAPITAL or
        Native.VK_LSHIFT or Native.VK_RSHIFT or Native.VK_LCONTROL or Native.VK_RCONTROL or
        Native.VK_LMENU or Native.VK_RMENU or Native.VK_LWIN or Native.VK_RWIN;

    public void Dispose()
    {
        _keyboard.Dispose();
        _mouse.Dispose();
        if (_winEventHook != 0)
        {
            Native.UnhookWinEvent(_winEventHook);
            _winEventHook = 0;
        }
    }
}
