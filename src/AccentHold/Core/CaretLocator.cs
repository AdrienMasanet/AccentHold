using System.Windows.Automation;
using System.Windows.Automation.Text;
using Accessibility;

namespace AccentHold.Core;

// Locates the text caret in the foreground app (screen pixels).
// Strategy: Win32/MSAA caret on the foreground thread -> UI Automation (text selection,
// then the focused element's real window, which may belong to another thread or even
// another process in WebView2/Electron apps) -> focused text control bounds.
// Returning false means "no active text input", in which case no popup is shown.
internal static class CaretLocator
{
    private static Guid _iidIAccessible = new("618736E0-3C3D-11CF-810C-00AA00389B71");

    // Upper bound for the window-tree scan, so a huge web app never stalls the hold.
    private const int ScanBudgetMs = 400;

    // Tallest control still treated as a text field rather than a document, in pixels.
    private const int MaxFieldHeightPx = 200;

    // Serialises lookups; a caller waits this long for its turn before giving up.
    private static readonly object LookupGate = new();
    private const int LookupWaitMs = 40;

    [ThreadStatic]
    private static bool _strict;

    // Which child window last held the caret, for which foreground window.
    private sealed record CaretWindow(nint Foreground, nint Window);
    private static CaretWindow? _lastCaretWindow;

    // The editor that answered last, so repeat popups skip the whole tree walk.
    private sealed record CaretSource(nint Foreground, AutomationElement Element);
    private static CaretSource? _cachedSource;

    // Shell experiences (Start menu, Search) render in a window band above anything an
    // application can reach, so a popup overlapping them would be invisible. Their window
    // rect is reported so the popup can be placed just outside it and stay visible.
    private static readonly HashSet<string> ShellOverlayProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "SearchHost", "SearchApp", "SearchUI", "StartMenuExperienceHost", "ShellExperienceHost", "LockApp",
    };

    public static bool TryGetShellOverlayRect(out Native.RECT rect)
    {
        rect = default;
        try
        {
            var fg = Native.GetForegroundWindow();
            if (fg == 0) return false;
            Native.GetWindowThreadProcessId(fg, out uint pid);
            if (pid == 0) return false;
            using var p = System.Diagnostics.Process.GetProcessById((int)pid);
            return ShellOverlayProcesses.Contains(p.ProcessName) && Native.GetWindowRect(fg, out rect);
        }
        catch { return false; }
    }

    // strict: only trust an editor that holds keyboard focus. Used while there is still
    // time to try again, so a half-built accessibility tree cannot make the menu latch
    // onto the wrong field; the relaxed pass is the last resort before giving up.
    public static bool TryLocate(out Native.RECT rectPx, out bool approximate, bool strict = false)
    {
        rectPx = default;
        approximate = false;
        // One lookup at a time: accessibility calls cross process boundaries, and letting
        // several run together turns a few milliseconds into a pile-up. A caller that finds
        // the door closed simply tries again on its next turn.
        if (!Monitor.TryEnter(LookupGate, LookupWaitMs)) return false;
        try { return Locate(ref rectPx, ref approximate, strict); }
        finally { Monitor.Exit(LookupGate); }
    }

    private static bool Locate(ref Native.RECT rectPx, ref bool approximate, bool strict)
    {
        _strict = strict;
        var foreground = Native.GetForegroundWindow();
        if (foreground == 0) return false;

        // Whatever is typed into belongs to the window in front: any caret reported from
        // outside it comes from another application's text box, never from this one.
        if (!Native.GetWindowRect(foreground, out var frame)) return false;

        // Fast path: a classic Win32 caret owned by the foreground thread.
        if (TryThreadCaret(0, ref rectPx, out var focusHwnd, depth: 0) && IsUsable(rectPx, frame)) return true;
        // UIA pass; touching the focused element also wakes Chromium's lazy accessibility.
        if (TryUiAutomation(ref rectPx, ref approximate) && IsUsable(rectPx, frame)) return true;
        // WinUI/WebView2 hosts (WhatsApp and friends) keep the editable document outside
        // the focus chain, often under a sibling window the focus never points at, so the
        // whole window tree gets scanned. Chromium builds that tree asynchronously, hence
        // the controller retrying while the key stays held.
        return TryWindowTreeText(foreground, focusHwnd, frame, ref rectPx);
    }

    // Dropped when the user switches windows: nothing remembered about the previous app
    // stays valid, and window handles are recycled by Windows once a window closes.
    public static void Forget()
    {
        Volatile.Write(ref _cachedSource, null);
        Volatile.Write(ref _lastCaretWindow, null);
    }

    // Runs the whole lookup once at startup: this is what pays the one-off cost of
    // starting the UI Automation stack and jitting the path, not the user's first hold.
    public static void Prime()
    {
        try
        {
            WarmUp();
            TryLocate(out _, out _);
        }
        catch { }
    }

    // Pre-touches UIA for the foreground app so Chromium-based apps have their
    // accessibility tree ready by the time the user holds a key.
    public static void WarmUp()
    {
        try
        {
            _ = AutomationElement.FocusedElement;
            var gui = new Native.GUITHREADINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Native.GUITHREADINFO>() };
            if (Native.GetGUIThreadInfo(0, ref gui) && gui.hwndFocus != 0)
                _ = AutomationElement.FromHandle(gui.hwndFocus).Current.ControlType;
        }
        catch { }
    }

    // Win32 caret and MSAA caret for one thread (0 = foreground thread); follows the
    // focus window onto another thread once (WebView2 renderers live out of process).
    private static bool TryThreadCaret(uint tid, ref Native.RECT rectPx, out nint focusHwnd, int depth)
    {
        focusHwnd = 0;
        var gui = new Native.GUITHREADINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Native.GUITHREADINFO>() };
        if (!Native.GetGUIThreadInfo(tid, ref gui)) return false;
        focusHwnd = gui.hwndFocus;
        if (gui.hwndCaret != 0)
        {
            var rc = gui.rcCaret;
            if (rc.Bottom - rc.Top > 0)
            {
                Native.MapWindowPoints(gui.hwndCaret, 0, ref rc, 2);
                rectPx = rc;
                return true;
            }
        }
        if (gui.hwndFocus != 0 && depth < 2)
        {
            var focusTid = Native.GetWindowThreadProcessId(gui.hwndFocus, 0);
            if (focusTid != 0 && focusTid != tid && TryThreadCaret(focusTid, ref rectPx, out _, depth + 1))
                return true;
        }
        return TryMsaaCaret(gui.hwndFocus != 0 ? gui.hwndFocus : Native.GetForegroundWindow(), ref rectPx);
    }

    // Walks the foreground window's own windows looking for a live caret: the focused one
    // first, then the window that answered last time for this app, then every descendant.
    // Bounded in time because a web app's tree can be large.
    private static bool TryWindowTreeText(nint foreground, nint focusHwnd, Native.RECT frame, ref Native.RECT rectPx)
    {
        var deadline = Environment.TickCount64 + ScanBudgetMs;
        // Asking the editor that answered last is a couple of milliseconds; walking a web
        // app's tree again is a couple of hundred, so the cached one is always tried first.
        // It is only reused while it still holds keyboard focus: that single check rules out
        // an editor left over from a closed window (handles get recycled) and one the user
        // has since left for another field.
        var cachedEl = Volatile.Read(ref _cachedSource);
        if (cachedEl is not null && cachedEl.Foreground == foreground && HasKeyboardFocus(cachedEl.Element))
        {
            Native.RECT cr = default;
            if (TryCaretRect(cachedEl.Element, ref cr) && IsWithin(cr, frame) && IsNearElement(cr, cachedEl.Element))
            {
                rectPx = cr;
                return true;
            }
        }
        if (TryWindowText(focusHwnd, frame, ref rectPx)) return true;

        // Scanning a whole web app tree is expensive; remembering which window held the
        // caret keeps every later popup in the same app as cheap as the first one.
        var cached = Volatile.Read(ref _lastCaretWindow);
        if (cached is not null && cached.Foreground == foreground && cached.Window != focusHwnd
            && TryWindowText(cached.Window, frame, ref rectPx)) return true;

        foreach (var hwnd in Native.ChildWindows(foreground))
        {
            if (Environment.TickCount64 > deadline) return false;
            if (hwnd == focusHwnd || hwnd == cached?.Window) continue;
            if (TryWindowText(hwnd, frame, ref rectPx, out var pickedEl))
            {
                Volatile.Write(ref _lastCaretWindow, new CaretWindow(foreground, hwnd));
                if (pickedEl is not null) Volatile.Write(ref _cachedSource, new CaretSource(foreground, pickedEl));
                return true;
            }
        }
        return foreground != focusHwnd && TryWindowText(foreground, frame, ref rectPx);
    }

    // Scans one window's documents and edits for a caret. A chat app's window holds many
    // of them (every history bubble is a document), so only carets that are actually on
    // screen count, and an editable one always wins over a read-only match.
    private static bool TryWindowText(nint hwnd, Native.RECT frame, ref Native.RECT rectPx) => TryWindowText(hwnd, frame, ref rectPx, out _);

    private static bool TryWindowText(nint hwnd, Native.RECT frame, ref Native.RECT rectPx, out AutomationElement? picked)
    {
        picked = null;
        if (hwnd == 0) return false;
        AutomationElement root;
        try { root = AutomationElement.FromHandle(hwnd); }
        catch { return false; }
        // Each stage is isolated: a provider that throws must never cost us the next one.
        return TryFocusedCaret(root, frame, ref rectPx, out picked) || TryRankedEditors(root, frame, ref rectPx, out picked);
    }

    // The caret belongs to whatever holds keyboard focus in this window; in a chat app
    // that is the compose box, while every message bubble is a document of its own.
    private static bool TryFocusedCaret(AutomationElement root, Native.RECT frame, ref Native.RECT rectPx, out AutomationElement? picked)
    {
        picked = null;
        try
        {
            var focused = root.FindFirst(TreeScope.Subtree,
                new PropertyCondition(AutomationElement.HasKeyboardFocusProperty, true));
            return focused is not null && TryCaretFromSelfOrAncestors(focused, frame, ref rectPx, out picked);
        }
        catch { return false; }
    }

    // Ranked so a chat app's compose box wins over its message bubbles: bubbles are
    // read-only and unfocusable, yet they are documents with a selection too.
    private static bool TryRankedEditors(AutomationElement root, Native.RECT frame, ref Native.RECT rectPx, out AutomationElement? picked)
    {
        picked = null;
        try
        {
            var editors = root.FindAll(TreeScope.Subtree, new OrCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit)));
            Native.RECT best = default;
            var bestScore = 0;
            foreach (AutomationElement editor in editors)
            {
                Native.RECT candidate = default;
                if (!TryCaretRect(editor, ref candidate) || !IsWithin(candidate, frame)) continue;
                // A caret far from its own editor is stale: web apps keep hidden inputs
                // around (a collapsed search box) that still answer with an old rectangle.
                if (!IsNearElement(candidate, editor)) continue;
                // The editor actually holding keyboard focus is the one being typed into;
                // an editable control beats a read-only one, and any of them beats a panel.
                var focused = HasKeyboardFocus(editor);
                if (_strict && !focused) continue;
                var score = (focused ? 4 : 0) + (IsEditable(editor) ? 2 : 0) + (IsKeyboardFocusable(editor) ? 1 : 0);
                if (score <= bestScore) continue;
                best = candidate;
                bestScore = score;
                picked = editor;
            }
            if (bestScore == 0) return false;
            rectPx = best;
            return true;
        }
        catch { return false; }
    }

    // A focused leaf rarely carries the text pattern itself; its editor ancestor does.
    private static bool TryCaretFromSelfOrAncestors(AutomationElement element, Native.RECT frame, ref Native.RECT rectPx, out AutomationElement? picked)
    {
        picked = null;
        try
        {
            var el = element;
            for (var depth = 0; el is not null && depth < 12; depth++)
            {
                Native.RECT candidate = default;
                if (TryCaretRect(el, ref candidate) && IsWithin(candidate, frame) && IsNearElement(candidate, el))
                {
                    rectPx = candidate;
                    picked = el;
                    return true;
                }
                el = TreeWalker.ControlViewWalker.GetParent(el);
            }
        }
        catch { }
        return false;
    }

    private static bool TryCaretRect(AutomationElement editor, ref Native.RECT rectPx)
    {
        try
        {
            if (!editor.TryGetCurrentPattern(TextPattern.Pattern, out var pattern) || pattern is not TextPattern tp) return false;
            var sel = tp.GetSelection();
            if (sel is not { Length: > 0 }) return false;
            var range = sel[^1];
            // Holding a key means an empty selection. A range that spans text is not a
            // caret: web apps expose whole panels as edits whose "selection" is everything.
            if (range.CompareEndpoints(TextPatternRangeEndpoint.Start, range, TextPatternRangeEndpoint.End) != 0) return false;
            return TryRangeRect(range, ref rectPx) && IsCaretShaped(rectPx);
        }
        catch { return false; }
    }

    private static bool IsEditable(AutomationElement editor)
    {
        try
        {
            return editor.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern)
                && pattern is ValuePattern vp && !vp.Current.IsReadOnly;
        }
        catch { return false; }
    }

    private static bool IsKeyboardFocusable(AutomationElement editor)
    {
        try { return editor.Current.IsKeyboardFocusable; }
        catch { return false; }
    }

    // An insertion point is a thin bar one line tall, never a block of content.
    private static bool IsCaretShaped(Native.RECT r)
    {
        var w = r.Right - r.Left;
        var h = r.Bottom - r.Top;
        return w >= 0 && w <= 8 && h >= 4 && h <= 200;
    }

    // Every path ends here: an anchor is only worth showing a menu at when it looks like
    // a caret and sits in the window being typed into. Without both, a provider handing
    // back a whole document's rectangle would park the menu in a corner of the screen.
    private static bool IsUsable(Native.RECT caret, Native.RECT frame) =>
        IsCaretShaped(caret) && IsWithin(caret, frame);

    // The caret has to belong to the editor that reported it. The margin is generous:
    // a caret legitimately overshoots its box by a line's padding, while a stale one
    // (a hidden search field answering with an old position) is off by whole screens.
    private static bool IsNearElement(Native.RECT caret, AutomationElement element)
    {
        try
        {
            var b = element.Current.BoundingRectangle;
            if (b.IsEmpty || b.Width <= 0 || b.Height <= 0) return true;
            const int slack = 48;
            return caret.Left >= b.Left - slack && caret.Right <= b.Right + slack
                && caret.Top >= b.Top - slack && caret.Bottom <= b.Bottom + slack;
        }
        catch { return true; }
    }

    private static bool HasKeyboardFocus(AutomationElement element)
    {
        try { return element.Current.HasKeyboardFocus; }
        catch { return false; }
    }

    // A caret belongs to the window it was reported from: anything outside it is either
    // scrolled-away content or, worse, another application's text box.
    private static bool IsWithin(Native.RECT caret, Native.RECT frame)
    {
        if (caret.Bottom - caret.Top <= 0) return false;
        return caret.Left >= frame.Left && caret.Right <= frame.Right
            && caret.Top >= frame.Top && caret.Bottom <= frame.Bottom;
    }

    private static bool TryMsaaCaret(nint hwnd, ref Native.RECT rectPx)
    {
        try
        {
            if (hwnd == 0) return false;
            Native.AccessibleObjectFromWindow(hwnd, Native.OBJID_CARET, ref _iidIAccessible, out var obj);
            if (obj is not IAccessible acc) return false;
            acc.accLocation(out var l, out var t, out var w, out var h, 0);
            if (h <= 0) return false;
            rectPx = new Native.RECT { Left = l, Top = t, Right = l + Math.Max(w, 1), Bottom = t + h };
            return true;
        }
        catch { return false; }
    }

    private static bool TryUiAutomation(ref Native.RECT rectPx, ref bool approximate)
    {
        try
        {
            var focused = AutomationElement.FocusedElement;
            if (focused is null) return false;

            // Web apps often focus a leaf node; the text pattern and the control type
            // that identify an editor may sit far up a deep DOM ancestor chain.
            AutomationElement? textControl = null;
            var el = focused;
            for (var depth = 0; el is not null && depth < 24; depth++)
            {
                if (el.TryGetCurrentPattern(TextPattern.Pattern, out var pattern) && pattern is TextPattern tp)
                {
                    var sel = tp.GetSelection();
                    if (sel is { Length: > 0 } && TryRangeRect(sel[^1], ref rectPx)) return true;
                    textControl ??= el;
                }
                else if (textControl is null)
                {
                    var ct = el.Current.ControlType;
                    if (ct == ControlType.Edit || ct == ControlType.Document) textControl = el;
                }
                el = TreeWalker.ControlViewWalker.GetParent(el);
            }

            // The caret may live on another thread or process (WebView2, Electron);
            // chase it through the focused element's real window handle.
            var hwnd = NativeWindowOf(focused);
            if (hwnd != 0)
            {
                var tid = Native.GetWindowThreadProcessId(hwnd, 0);
                if (tid != 0 && TryThreadCaret(tid, ref rectPx, out _, depth: 1)) return true;
                if (TryMsaaCaret(hwnd, ref rectPx)) return true;
            }

            // Last resort: anchor at the start of a focused text field whose caret stayed
            // hidden. Only a field-sized control qualifies, since the bounds of a whole
            // document say nothing about where the typing happens.
            if (textControl is null) return false;
            var b = textControl.Current.BoundingRectangle;
            if (b.IsEmpty || b.Height <= 0 || b.Height > MaxFieldHeightPx) return false;
            rectPx = new Native.RECT
            {
                Left = (int)b.Left,
                Top = (int)b.Top,
                Right = (int)b.Left + 1,
                Bottom = (int)b.Bottom,
            };
            approximate = true;
            return true;
        }
        catch { return false; }
    }

    private static nint NativeWindowOf(AutomationElement? el)
    {
        try
        {
            for (var depth = 0; el is not null && depth < 24; depth++)
            {
                var h = el.Current.NativeWindowHandle;
                if (h != 0) return h;
                el = TreeWalker.ControlViewWalker.GetParent(el);
            }
        }
        catch { }
        return 0;
    }

    // Turns a caret selection into an insertion point. An empty selection has no rectangle
    // of its own, and some providers answer with the start of the whole block instead of
    // the caret, so the trailing edge of the character just typed is measured first.
    private static bool TryRangeRect(TextPatternRange range, ref Native.RECT rectPx)
    {
        if (TryEdgeOfNeighbourCharacter(range, before: true, ref rectPx)) return true;

        var rects = range.GetBoundingRectangles();
        if (rects.Length > 0 && rects[^1].Height > 0)
        {
            var r = rects[^1];
            rectPx = new Native.RECT { Left = (int)r.Left, Top = (int)r.Top, Right = (int)r.Right, Bottom = (int)r.Bottom };
            return true;
        }
        // Start of the text: the following character's leading edge is the caret.
        return TryEdgeOfNeighbourCharacter(range, before: false, ref rectPx);
    }

    private static bool TryEdgeOfNeighbourCharacter(TextPatternRange range, bool before, ref Native.RECT rectPx)
    {
        try
        {
            var probe = range.Clone();
            var endpoint = before ? TextPatternRangeEndpoint.Start : TextPatternRangeEndpoint.End;
            if (probe.MoveEndpointByUnit(endpoint, TextUnit.Character, before ? -1 : 1) == 0) return false;
            var rects = probe.GetBoundingRectangles();
            if (rects.Length == 0) return false;
            // A wrapped line yields several rectangles; the caret sits on the one next to it.
            var r = before ? rects[^1] : rects[0];
            if (r.Height <= 0) return false;
            var x = (int)(before ? r.Right : r.Left);
            rectPx = new Native.RECT { Left = x, Top = (int)r.Top, Right = x + 1, Bottom = (int)r.Bottom };
            return true;
        }
        catch { return false; }
    }
}
