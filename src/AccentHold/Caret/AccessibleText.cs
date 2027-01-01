using AccentHold.Display;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.UI.Accessibility;

namespace AccentHold.Caret;

// Asks UI Automation, the interface screen readers use, about the text being edited.
internal sealed unsafe class AccessibleText
{
    // An application that answers slower than this is stuck, or as good as.
    private const uint TimeoutMs = 500;

    // A field smaller than this only exists to receive the keys of an editor drawn elsewhere.
    private const int SmallestField = 6;

    // Proven: the character before the caret is the one just typed. Suggestion: the application selected the rest of a word.
    internal readonly record struct Answer(
        PixelRect Field, bool IsVisible, bool IsEditable, PixelRect? Caret = null, bool IsProven = false, bool HasSuggestion = false);

    private sealed record Editor(HWND Window, IUIAutomationElement Element);

    private sealed record Question(Keystroke Key, Task<Answer?> Answer);

    // Tried again for the next letter should it fail.
    private readonly Lazy<Client> _client = new(() => new Client(), LazyThreadSafetyMode.PublicationOnly);
    private readonly Lock _gate = new();
    private Question? _question;
    private Editor? _embedded;

    // Null when nothing is known in time; asking again then goes on waiting for the same answer.
    public Answer? Ask(Keystroke key, int patienceMs)
    {
        Question question;
        lock (_gate)
        {
            // One question at a time, lest a stuck application should tie up a thread for each letter.
            if (_question is not { Answer.IsCompleted: false })
                _question = new Question(key, Task.Run(() => Attempt<Answer?>(() => AnswerFor(key.Window, key.Letter))));
            question = _question;
        }
        return question.Answer.Wait(patienceMs) && ReferenceEquals(question.Key, key) ? question.Answer.Result : null;
    }

    // Applications answer by themselves: they fail in every possible way, and vanish with their window.
    private static T? Attempt<T>(Func<T?> question)
    {
        try { return question(); }
        catch (Exception) { return default; }
    }

    private Answer AnswerFor(HWND window, char typed)
    {
        var client = _client.Value;
        var focus = client.Automation.GetFocusedElementBuildCache(client.Request);
        var editor = client.TextAround(focus);
        // The focus chain stops at the host of an embedded browser: the real focus has to be looked for below it.
        if (editor is null && Client.IsContainer(focus)) editor = FindEmbedded(client, window);
        editor ??= focus;

        PixelRect field = editor.CachedBoundingRectangle;
        var isVisible = !editor.CachedIsOffscreen && Math.Min(field.Width, field.Height) >= SmallestField
            && field.Overlaps(Screens.FrameOf(window));
        // The real editor of a hidden field may be the element inside it.
        var isEditable = Client.IsWritable(editor) || (!isVisible && client.HasWritableChild(editor));
        var answer = new Answer(field, isVisible, isEditable);
        // The field is worth knowing even when it fails to tell about its text.
        return Attempt<Answer?>(() => WithCaret(answer, editor, typed)) ?? answer;
    }

    private static Answer WithCaret(Answer answer, IUIAutomationElement editor, char typed)
    {
        if (Client.TextOf(editor)?.GetSelection() is not { Length: > 0 } selections) return answer;

        // What typing leaves selected is a suggestion, and the caret stands before it.
        var selection = selections.GetElement(selections.Length - 1);
        var caret = selection.Clone();
        caret.MoveEndpointByRange(TextPatternRangeEndpoint.TextPatternRangeEndpoint_End, selection,
            TextPatternRangeEndpoint.TextPatternRangeEndpoint_Start);
        var isProven = IsAfter(caret, typed, out var place);
        return answer with
        {
            Caret = place,
            IsProven = isProven,
            IsEditable = answer.IsEditable || Client.IsWritable(caret),
            HasSuggestion = isProven && !string.IsNullOrWhiteSpace(selection.GetText(8).ToString()),
        };
    }

    // Finds the text that has the focus anywhere in the window, starting with the one that had it last time.
    private IUIAutomationElement? FindEmbedded(Client client, HWND window)
    {
        if (_embedded is { } last && last.Window == window
            && client.Refresh(last.Element) is { } element && element.CachedHasKeyboardFocus) return element;
        var root = client.Automation.ElementFromHandle(window);
        var found = root.FindFirstBuildCache(TreeScope.TreeScope_Subtree, client.IsFocusedText, client.Request);
        // Failing that, the focus may be on a part of the text; the innermost focused element is the right one.
        if (found is null && root.FindAllBuildCache(TreeScope.TreeScope_Subtree, client.IsFocused, client.Request) is { Length: > 0 } focused)
            found = client.TextAround(focused.GetElement(focused.Length - 1));
        _embedded = found is null ? null : new Editor(window, found);
        return found;
    }

    // Locates the caret by its neighbour, since an empty range often has no rectangle or that of the whole text.
    private static bool IsAfter(IUIAutomationTextRange caret, char typed, out PixelRect? place)
    {
        var previous = caret.Clone();
        var hasPrevious = previous.MoveEndpointByUnit(TextPatternRangeEndpoint.TextPatternRangeEndpoint_Start, TextUnit.TextUnit_Character, -1) != 0;
        place = hasPrevious && LastRectangle(previous) is { } letter ? EdgeAt(letter.Right, letter)
            : LastRectangle(caret) is { } own ? EdgeAt(own.Left, own)
            : null;
        return hasPrevious && previous.GetText(2).ToString() is { Length: 1 } text
            && char.ToUpperInvariant(text[0]) == char.ToUpperInvariant(typed);
    }

    private static PixelRect EdgeAt(int x, PixelRect line) => new(x, line.Top, x + 1, line.Bottom);

    private static PixelRect? LastRectangle(IUIAutomationTextRange range)
    {
        var rectangles = range.GetBoundingRectangles();
        if (rectangles is null) return null;
        try
        {
            // Four numbers for each line: left, top, width, height.
            if (PInvoke.SafeArrayGetUBound(rectangles, 1, out var last).Failed || last < 3) return null;
            PInvoke.SafeArrayAccessData(rectangles, out var data).ThrowOnFailure();
            var line = new ReadOnlySpan<double>(data, last + 1)[^4..];
            var rectangle = new PixelRect((int)line[0], (int)line[1], (int)(line[0] + line[2]), (int)(line[1] + line[3]));
            PInvoke.SafeArrayUnaccessData(rectangles);
            return rectangle.Height > 0 ? rectangle : null;
        }
        finally { PInvoke.SafeArrayDestroy(rectangles); }
    }

    // The connection to UI Automation, with everything needed fetched in a single round trip.
    private sealed class Client
    {
        public IUIAutomation2 Automation { get; } = (IUIAutomation2)new CUIAutomation8();
        public IUIAutomationCacheRequest Request { get; }
        public IUIAutomationCondition IsFocused { get; }
        public IUIAutomationCondition IsFocusedText { get; }

        private readonly IUIAutomationTreeWalker _texts;
        private readonly IUIAutomationCondition _isWritable;

        public Client()
        {
            Automation.ConnectionTimeout = TimeoutMs;
            Automation.TransactionTimeout = TimeoutMs;
            Request = Automation.CreateCacheRequest();
            Request.AddPattern(UIA_PATTERN_ID.UIA_TextPatternId);
            foreach (var property in new[]
            {
                UIA_PROPERTY_ID.UIA_BoundingRectanglePropertyId, UIA_PROPERTY_ID.UIA_ControlTypePropertyId,
                UIA_PROPERTY_ID.UIA_HasKeyboardFocusPropertyId, UIA_PROPERTY_ID.UIA_IsOffscreenPropertyId,
                UIA_PROPERTY_ID.UIA_ValueIsReadOnlyPropertyId,
            }) Request.AddProperty(property);

            var hasText = Automation.CreatePropertyCondition(UIA_PROPERTY_ID.UIA_IsTextPatternAvailablePropertyId, true);
            IsFocused = Automation.CreatePropertyCondition(UIA_PROPERTY_ID.UIA_HasKeyboardFocusPropertyId, true);
            IsFocusedText = Automation.CreateAndCondition(IsFocused, hasText);
            _isWritable = Automation.CreatePropertyCondition(UIA_PROPERTY_ID.UIA_ValueIsReadOnlyPropertyId, false);
            _texts = Automation.CreateTreeWalker(hasText);
        }

        // The element itself if it holds text, or the nearest one around it that does.
        public IUIAutomationElement? TextAround(IUIAutomationElement element) => Attempt(() =>
            _texts.NormalizeElementBuildCache(element, Request) is { } found && TextOf(found) is not null ? found : null);

        public static IUIAutomationTextPattern? TextOf(IUIAutomationElement element) =>
            element.GetCachedPattern(UIA_PATTERN_ID.UIA_TextPatternId) as IUIAutomationTextPattern;

        public IUIAutomationElement? Refresh(IUIAutomationElement element) => Attempt(() => element.BuildUpdatedCache(Request));

        public bool HasWritableChild(IUIAutomationElement element) =>
            element.FindFirst(TreeScope.TreeScope_Children, _isWritable) is not null;

        public static bool IsContainer(IUIAutomationElement element) => element.CachedControlType is
            UIA_CONTROLTYPE_ID.UIA_WindowControlTypeId or UIA_CONTROLTYPE_ID.UIA_PaneControlTypeId or
            UIA_CONTROLTYPE_ID.UIA_GroupControlTypeId or UIA_CONTROLTYPE_ID.UIA_CustomControlTypeId;

        // Lists, sliders and dates have a value to change as well, but take no text.
        public static bool IsWritable(IUIAutomationElement element) =>
            (TextOf(element) is not null || element.CachedControlType is UIA_CONTROLTYPE_ID.UIA_EditControlTypeId or UIA_CONTROLTYPE_ID.UIA_DocumentControlTypeId)
            && element.GetCachedPropertyValueEx(UIA_PROPERTY_ID.UIA_ValueIsReadOnlyPropertyId, ignoreDefaultValue: true) is false;

        public static bool IsWritable(IUIAutomationTextRange range) =>
            range.GetAttributeValue(UIA_TEXTATTRIBUTE_ID.UIA_IsReadOnlyAttributeId) is false;
    }
}
