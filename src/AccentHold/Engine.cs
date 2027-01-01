using AccentHold.Caret;
using AccentHold.Configuration;
using AccentHold.Holding;
using AccentHold.Input;

namespace AccentHold;

// The working parts, wired together: keys come in from the hooks, accents go out to the application.
internal sealed class Engine : IDisposable
{
    private readonly InputThread _thread = new();
    private readonly CaretFinder _finder = new();
    private readonly HoldController _controller;
    private readonly KeyboardHook _keyboard;
    private readonly MouseHook _mouse;
    private ForegroundWatcher? _foreground;

    public Engine(IAccentMenu menu, Func<Preferences> preferences)
    {
        _controller = new HoldController(_finder, menu, new KeyboardLayout(), preferences, TextInjector.Replace, _thread.Post);
        _keyboard = new KeyboardHook(_controller.OnKey);
        _mouse = new MouseHook(point => _controller.OnMouse(point.X, point.Y));
        _controller.MenuToggled += isOpen => _mouse.IsActive = isOpen;
        menu.Picked += index => _thread.Post(() => _controller.OnPicked(index));
        _thread.Run(() =>
        {
            _keyboard.Install();
            _foreground = new ForegroundWatcher(OnForegroundChanged);
        });
    }

    public bool IsEnabled
    {
        set => _thread.Post(() => _controller.IsEnabled = value);
    }

    // Goes through a search once, so that the first real one finds everything loaded.
    public void Prepare() => Task.Run(() =>
    {
        var key = _finder.Press('e');
        _finder.Find(key, delayMs: 0, CancellationToken.None);
        _finder.IsSuggestionSelected(key);
    });

    private void OnForegroundChanged()
    {
        _controller.OnForegroundChanged();
        // The latest hook comes first and cannot have been dropped, so each window starts with a fresh one.
        _keyboard.Install();
    }

    public void Dispose()
    {
        _thread.Run(() =>
        {
            _keyboard.Dispose();
            _mouse.Dispose();
            _foreground?.Dispose();
        });
        _thread.Dispose();
    }
}
