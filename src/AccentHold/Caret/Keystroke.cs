using Windows.Win32.Foundation;

namespace AccentHold.Caret;

// A letter on its way to an application, and how things stood just before it landed.
internal sealed record Keystroke(
    char Letter, HWND Window, long Time, CaretHabits Habits, Task<AnnouncedCaret.Reading?> Caret, Task<ScreenWatch?> Watch);
