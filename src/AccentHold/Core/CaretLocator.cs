using System.Windows.Automation;
using System.Windows.Automation.Text;
using Accessibility;

namespace AccentHold.Core;

// Finds where text is being typed in the foreground app, in physical screen pixels.
internal static class CaretLocator
{
    private static Guid _iidIAccessible = new("618736E0-3C3D-11CF-810C-00AA00389B71");

    // Cap on the window-tree walk so a huge web app never stalls a hold.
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

    // Shell surfaces (Start, Search) sit above every app window; their rect lets the popup step aside.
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

    // strict trusts only what holds keyboard focus, relaxed also other editors' carets.
    public static bool TryLocate(out Native.RECT rectPx, out bool approximate, bool strict = false)
    {
        rectPx = default;
        approximate = false;
        // One lookup at a time, since concurrent accessibility calls pile up; a caller finding it busy retries later.
        if (!Monitor.TryEnter(LookupGate, LookupWaitMs)) return false;
        try { return Locate(ref rectPx, ref approximate, strict); }
        finally { Monitor.Exit(LookupGate); }
    }

    private static bool Locate(ref Native.RECT rectPx, ref bool approximate, bool strict)
    {
        _strict = strict;
        var foreground = Native.GetForegroundWindow();
        if (foreground == 0) return false;

        // Whatever is typed into belongs to the window in front, so carets outside it are ignored.
        if (!Native.GetWindowRect(foreground, out var frame)) return false;

        // The system caret is authoritative; most native, WinForms, WPF, console and Firefox apps have one.
        if (TryThreadCaret(0, ref rectPx, out var focusHwnd, depth: 0) && IsUsable(rectPx, frame)) return true;
        // UIA text geometry from the focused element; touching it also wakes Chromium's lazy accessibility.
        if (TryUiAutomation(ref rectPx, ref approximate) && IsUsable(rectPx, frame)) return true;
        // WinUI/WebView2 hosts keep their editor outside the focus chain, under a sibling window.
        return TryWindowTreeText(foreground, focusHwnd, frame, ref rectPx);
    }

    // Dropped on every window switch: nothing learned about the previous app stays valid, handles get recycled.
    public static void Forget()
    {
        Volatile.Write(ref _cachedSource, null);
        Volatile.Write(ref _lastCaretWindow, null);
    }

    // Runs a full lookup at startup so the first hold does not pay for starting UI Automation.
    public static void Prime()
    {
        try
        {
            WarmUp();
            TryLocate(out _, out _);
        }
        catch { }
    }

    // Touches the foreground app's accessibility tree early, since Chromium builds it lazily.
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

    // System caret, then MSAA caret, for one thread (0 = foreground); follows the focus onto another thread once.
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
            if (focusTid != 0 && focusTid != tid && TryThreadCaret(focusTid, ref rectPx, out _, depth + 1)) return true;
        }
        return TryMsaaCaret(gui.hwndFocus != 0 ? gui.hwndFocus : Native.GetForegroundWindow(), ref rectPx);
    }

    // Walks the foreground window's own windows for a live caret: cached editor, focus, last winner, then all.
    private static bool TryWindowTreeText(nint foreground, nint focusHwnd, Native.RECT frame, ref Native.RECT rectPx)
    {
        var deadline = Environment.TickCount64 + ScanBudgetMs;
        // The cached editor is reused only while it holds keyboard focus, which rules out closed windows and left fields.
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

    private static bool TryWindowText(nint hwnd, Native.RECT frame, ref Native.RECT rectPx) => TryWindowText(hwnd, frame, ref rectPx, out _);

    // Scans one window's documents and edits; each stage is isolated so a throwing provider never skips the next.
    private static bool TryWindowText(nint hwnd, Native.RECT frame, ref Native.RECT rectPx, out AutomationElement? picked)
    {
        picked = null;
        if (hwnd == 0) return false;
        AutomationElement root;
        try { root = AutomationElement.FromHandle(hwnd); }
        catch { return false; }
        return TryFocusedCaret(root, frame, ref rectPx, out picked) || TryRankedEditors(root, frame, ref rectPx, out picked);
    }

    // The caret belongs to whatever holds keyboard focus in this window, not to the read-only documents around it.
    private static bool TryFocusedCaret(AutomationElement root, Native.RECT frame, ref Native.RECT rectPx, out AutomationElement? picked)
    {
        picked = null;
        try
        {
            var focused = root.FindFirst(TreeScope.Subtree, new PropertyCondition(AutomationElement.HasKeyboardFocusProperty, true));
            return focused is not null && TryCaretFromSelfOrAncestors(focused, frame, ref rectPx, out picked);
        }
        catch { return false; }
    }

    // Ranks candidate editors so a focused, editable one beats read-only documents such as chat bubbles.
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
                // A caret far from its own editor is stale, as hidden inputs keep answering with old rectangles.
                if (!IsNearElement(candidate, editor)) continue;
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

    // An empty selection is the caret; a range spanning text is a selection or a whole panel, never a caret.
    private static bool TryCaretRect(AutomationElement editor, ref Native.RECT rectPx)
    {
        try
        {
            if (!editor.TryGetCurrentPattern(TextPattern.Pattern, out var pattern) || pattern is not TextPattern tp) return false;
            var sel = tp.GetSelection();
            if (sel is not { Length: > 0 }) return false;
            var range = sel[^1];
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

    // Every anchor must look like a caret and sit in the window being typed into, never in a screen corner.
    private static bool IsUsable(Native.RECT caret, Native.RECT frame) =>
        IsCaretShaped(caret) && IsWithin(caret, frame);

    // A caret near its editor is live; one off by whole screens is a stale answer from a hidden input.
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

    // A caret belongs to the window it was reported from; anything outside is scrolled away or another app's.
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

    // Caret from the focused element's text pattern, or through its real window on another thread or process.
    private static bool TryUiAutomation(ref Native.RECT rectPx, ref bool approximate)
    {
        try
        {
            var focused = AutomationElement.FocusedElement;
            if (focused is null) return false;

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

            var hwnd = NativeWindowOf(focused);
            if (hwnd != 0)
            {
                var tid = Native.GetWindowThreadProcessId(hwnd, 0);
                if (tid != 0 && TryThreadCaret(tid, ref rectPx, out _, depth: 1)) return true;
                if (TryMsaaCaret(hwnd, ref rectPx)) return true;
            }

            // Last resort: the start of a focused field whose caret stays hidden, if field-sized rather than a document.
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

    // Measures the insertion point from the character just typed, since some providers return the whole block.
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
        return TryEdgeOfNeighbourCharacter(range, before: false, ref rectPx);
    }

    // Trailing edge of the previous character, or leading edge of the next one at the start of the text.
    private static bool TryEdgeOfNeighbourCharacter(TextPatternRange range, bool before, ref Native.RECT rectPx)
    {
        try
        {
            var probe = range.Clone();
            var endpoint = before ? TextPatternRangeEndpoint.Start : TextPatternRangeEndpoint.End;
            if (probe.MoveEndpointByUnit(endpoint, TextUnit.Character, before ? -1 : 1) == 0) return false;
            var rects = probe.GetBoundingRectangles();
            if (rects.Length == 0) return false;
            var r = before ? rects[^1] : rects[0];
            if (r.Height <= 0) return false;
            var x = (int)(before ? r.Right : r.Left);
            rectPx = new Native.RECT { Left = x, Top = (int)r.Top, Right = x + 1, Bottom = (int)r.Bottom };
            return true;
        }
        catch { return false; }
    }
}
