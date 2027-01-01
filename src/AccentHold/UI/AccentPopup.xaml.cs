using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using AccentHold.Caret;
using AccentHold.Display;
using AccentHold.Holding;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace AccentHold.UI;

// The accent menu. Its window stays up for good, away from every display when closed: showing it anew would flash its last content.
internal sealed partial class AccentPopup : Window, IAccentMenu
{
    // The room its shadow takes around the visible box, as in the markup.
    private const int ShadowDip = 12;
    private const int FadeMs = 130;

    // Where Windows itself puts minimised windows.
    private const int Away = -32000;

    // HWND_TOPMOST: in front of every ordinary window.
    private static readonly HWND InFront = new(-1);

    private readonly ObservableCollection<AccentOption> _options = [];
    private readonly HWND _window;
    private bool _isTrackingLeave;

    public event Action<int>? Picked;

    public AccentPopup()
    {
        InitializeComponent();
        Items.ItemsSource = _options;
        _window = (HWND)new WindowInteropHelper(this).EnsureHandle();
        // Never takes the focus, and stays out of Alt+Tab.
        var style = (WINDOW_EX_STYLE)PInvoke.GetWindowLong(_window, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        style |= WINDOW_EX_STYLE.WS_EX_NOACTIVATE | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW;
        PInvoke.SetWindowLong(_window, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, (int)style);
        // The routed mouse events of WPF miss the first click on a window that is never activated.
        HwndSource.FromHwnd(_window)!.AddHook(OnMessage);
        MoveTo(Away, Away);
        Show();
    }

    // Lays the menu out once, unseen, so that opening it for the first time takes no longer than later.
    public void Prepare(IReadOnlyList<string> variants)
    {
        Fill(variants, scale: 1);
        UpdateLayout();
        _options.Clear();
    }

    public void Open(Anchor anchor, IReadOnlyList<string> variants, double scale) => Post(() =>
    {
        // Laid out and moved while still see-through, so that the first visible frame is the final one.
        SetOpacity(0);
        Fill(variants, scale);
        // Landing on a display of another scale changes the size, hence the second pass.
        for (var pass = 0; pass < 2; pass++)
        {
            UpdateLayout();
            MoveNextTo(anchor);
        }
        BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(FadeMs)) { EasingFunction = new QuadraticEase() });
    });

    public void Select(int index) => Post(() =>
    {
        foreach (var option in _options) option.IsSelected = option.Index == index;
    });

    public void Dismiss() => Post(() =>
    {
        SetOpacity(0);
        MoveTo(Away, Away);
        Hover(null);
    });

    public bool Covers(int x, int y) => PInvoke.WindowFromPoint(new System.Drawing.Point(x, y)) == _window;

    private void Post(Action action) => Dispatcher.BeginInvoke(DispatcherPriority.Send, action);

    private void Fill(IReadOnlyList<string> variants, double scale)
    {
        Theme.Apply(Resources);
        Items.LayoutTransform = new ScaleTransform(scale, scale);
        _options.Clear();
        for (var i = 0; i < variants.Count; i++) _options.Add(new AccentOption(variants[i], i));
    }

    private void MoveNextTo(Anchor anchor)
    {
        var (x, y) = (anchor.Caret.CenterX, anchor.Caret.CenterY);
        var scale = Screens.ScaleAt(x, y);
        var shadow = (int)Math.Round(ShadowDip * scale);
        var (left, top) = PopupPlacement.Place(anchor,
            (int)Math.Ceiling(ActualWidth * scale) - 2 * shadow, (int)Math.Ceiling(ActualHeight * scale) - 2 * shadow,
            scale, Screens.WorkAreaAt(x, y), Screens.ShellPanelInFront());
        MoveTo(left - shadow, top - shadow);
    }

    private void MoveTo(int x, int y) =>
        PInvoke.SetWindowPos(_window, InFront, x, y, 0, 0, SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);

    private void SetOpacity(double value)
    {
        BeginAnimation(OpacityProperty, null);
        Opacity = value;
    }

    private nint OnMessage(nint window, int message, nint wParam, nint lParam, ref bool isHandled)
    {
        switch ((uint)message)
        {
            // WPF would take the focus on the first click, in spite of the window's style.
            case PInvoke.WM_MOUSEACTIVATE:
                isHandled = true;
                return (nint)PInvoke.MA_NOACTIVATE;
            case PInvoke.WM_MOUSEMOVE:
                TrackLeave();
                Hover(OptionAt(lParam));
                break;
            case PInvoke.WM_MOUSELEAVE:
                _isTrackingLeave = false;
                Hover(null);
                break;
            case PInvoke.WM_LBUTTONUP when OptionAt(lParam) is { } option:
                isHandled = true;
                Picked?.Invoke(option.Index);
                break;
        }
        return 0;
    }

    // The option under a point given by a mouse message, in pixels from the window's corner.
    private AccentOption? OptionAt(nint position)
    {
        if (PresentationSource.FromVisual(this)?.CompositionTarget is not { } target) return null;
        var point = target.TransformFromDevice.Transform(new Point((short)position, (short)(position >> 16)));
        AccentOption? found = null;
        VisualTreeHelper.HitTest(this, null, hit =>
        {
            found = (hit.VisualHit as FrameworkElement)?.DataContext as AccentOption;
            return found is null ? HitTestResultBehavior.Continue : HitTestResultBehavior.Stop;
        }, new PointHitTestParameters(point));
        return found;
    }

    private void Hover(AccentOption? hovered)
    {
        foreach (var option in _options) option.IsHovered = option == hovered;
    }

    private void TrackLeave()
    {
        if (_isTrackingLeave) return;
        var request = new TRACKMOUSEEVENT
        {
            cbSize = (uint)Unsafe.SizeOf<TRACKMOUSEEVENT>(),
            dwFlags = TRACKMOUSEEVENT_FLAGS.TME_LEAVE,
            hwndTrack = _window,
        };
        _isTrackingLeave = PInvoke.TrackMouseEvent(ref request);
    }
}
