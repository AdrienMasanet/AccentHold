using System.Collections.Concurrent;
using AccentHold.Caret;
using AccentHold.Configuration;
using AccentHold.Display;
using AccentHold.Holding;
using AccentHold.Input;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace AccentHold.Tests;

[TestClass]
internal sealed class HoldControllerTests
{
    private const VIRTUAL_KEY E = VIRTUAL_KEY.VK_E;

    private readonly Bench _bench = new();

    [TestMethod]
    public void A_letter_held_down_opens_its_menu()
    {
        Assert.IsFalse(_bench.Press(E));
        _bench.Find();

        CollectionAssert.AreEqual(new[] { "é", "è", "ê" }, _bench.Menu);
    }

    [TestMethod]
    public void A_letter_let_go_in_time_opens_nothing()
    {
        _bench.Press(E);
        Assert.IsFalse(_bench.Release(E));
        _bench.Find();

        Assert.IsNull(_bench.Menu);
    }

    [TestMethod]
    public void Repeats_are_kept_from_the_application()
    {
        _bench.Press(E);
        Assert.IsTrue(_bench.Repeat(E));
        _bench.Find();

        Assert.IsTrue(_bench.Repeat(E));
        Assert.IsNotNull(_bench.Menu);
        // The application saw the press, so it must see the release.
        Assert.IsFalse(_bench.Release(E));
    }

    [TestMethod]
    public void Without_a_caret_the_key_goes_back_to_repeating()
    {
        _bench.Press(E);
        _bench.FindNothing();

        Assert.IsNull(_bench.Menu);
        Assert.IsFalse(_bench.Repeat(E));
    }

    [TestMethod]
    [DataRow(VIRTUAL_KEY.VK_2)]
    [DataRow(VIRTUAL_KEY.VK_NUMPAD2)]
    public void A_digit_picks_its_variant(VIRTUAL_KEY digit)
    {
        _bench.Open(E);

        Assert.IsTrue(_bench.Press(digit));
        Assert.AreEqual("1:è", _bench.Typed);
        Assert.IsNull(_bench.Menu);
        // Nothing of the digit reaches the application, down to its release.
        Assert.IsTrue(_bench.Repeat(digit));
        Assert.IsTrue(_bench.Release(digit));
    }

    [TestMethod]
    public void A_digit_without_a_variant_closes_the_menu_and_types()
    {
        _bench.Open(E);

        Assert.IsFalse(_bench.Press(VIRTUAL_KEY.VK_9));
        Assert.AreEqual("", _bench.Typed);
        Assert.IsNull(_bench.Menu);
    }

    [TestMethod]
    public void Zero_picks_the_tenth()
    {
        _bench.Config = "[accents]\ne = 1 2 3 4 5 6 7 8 9 ten eleven";
        _bench.Open(E);
        _bench.Press(VIRTUAL_KEY.VK_0);

        Assert.AreEqual("1:ten", _bench.Typed);
    }

    [TestMethod]
    [DataRow(VIRTUAL_KEY.VK_RETURN)]
    [DataRow(VIRTUAL_KEY.VK_SPACE)]
    public void Arrows_choose_and_a_key_confirms(VIRTUAL_KEY confirm)
    {
        _bench.Open(E);
        Assert.IsTrue(_bench.Tap(VIRTUAL_KEY.VK_RIGHT));
        Assert.IsTrue(_bench.Tap(VIRTUAL_KEY.VK_RIGHT));
        Assert.AreEqual(1, _bench.Selected);

        Assert.IsTrue(_bench.Tap(confirm));
        Assert.AreEqual("1:è", _bench.Typed);
    }

    [TestMethod]
    public void The_left_arrow_enters_by_the_end_and_goes_round()
    {
        _bench.Open(E);
        _bench.Press(VIRTUAL_KEY.VK_LEFT);
        Assert.AreEqual(2, _bench.Selected);

        _bench.Repeat(VIRTUAL_KEY.VK_LEFT);
        _bench.Repeat(VIRTUAL_KEY.VK_LEFT);
        _bench.Repeat(VIRTUAL_KEY.VK_LEFT);
        Assert.AreEqual(2, _bench.Selected);
    }

    [TestMethod]
    public void Enter_belongs_to_the_application_while_nothing_is_selected()
    {
        _bench.Open(E);

        Assert.IsFalse(_bench.Press(VIRTUAL_KEY.VK_RETURN));
        Assert.IsNull(_bench.Menu);
    }

    [TestMethod]
    public void Escape_closes_the_menu_and_nothing_else()
    {
        _bench.Open(E);

        Assert.IsTrue(_bench.Tap(VIRTUAL_KEY.VK_ESCAPE));
        Assert.IsNull(_bench.Menu);
        Assert.IsFalse(_bench.Tap(VIRTUAL_KEY.VK_ESCAPE));
    }

    [TestMethod]
    public void Another_letter_closes_the_menu_and_starts_its_own_hold()
    {
        _bench.Open(E);

        Assert.IsFalse(_bench.Press(VIRTUAL_KEY.VK_A));
        Assert.IsNull(_bench.Menu);
        _bench.Find();
        CollectionAssert.AreEqual(new[] { "à", "â" }, _bench.Menu);
    }

    [TestMethod]
    public void The_menu_stays_once_the_key_is_let_go()
    {
        _bench.Open(E);
        _bench.Release(E);
        Assert.IsNotNull(_bench.Menu);

        _bench.Press(VIRTUAL_KEY.VK_1);
        Assert.AreEqual("1:é", _bench.Typed);
    }

    [TestMethod]
    public void Letting_go_of_shift_does_not_end_a_capital()
    {
        _bench.Press(VIRTUAL_KEY.VK_LSHIFT);
        _bench.Press(E);
        _bench.Release(VIRTUAL_KEY.VK_LSHIFT);
        _bench.Find();

        Assert.IsNotNull(_bench.Menu);
        _bench.Press(VIRTUAL_KEY.VK_LSHIFT);
        Assert.IsNotNull(_bench.Menu);
    }

    [TestMethod]
    public void A_shortcut_is_no_letter()
    {
        _bench.IsShortcutHeld = true;
        _bench.Press(E);

        Assert.IsFalse(_bench.IsSearching);
        Assert.IsFalse(_bench.Repeat(E));
    }

    [TestMethod]
    [DataRow(VIRTUAL_KEY.VK_RETURN, true)]
    [DataRow(VIRTUAL_KEY.VK_LEFT, true)]
    [DataRow(VIRTUAL_KEY.VK_F2, true)]
    [DataRow(VIRTUAL_KEY.VK_BACK, false)]
    [DataRow(VIRTUAL_KEY.VK_SPACE, false)]
    public void Keys_that_move_the_caret_are_noted(VIRTUAL_KEY key, bool isNoted)
    {
        _bench.Press(key);

        Assert.AreEqual(isNoted, _bench.HasJumped);
    }

    [TestMethod]
    public void The_mouse_closes_the_menu_unless_it_is_over_it()
    {
        _bench.Open(E);
        _bench.Controller.OnMouse(Bench.MenuX, 0);
        Assert.IsNotNull(_bench.Menu);

        _bench.Controller.OnMouse(Bench.MenuX + 1, 0);
        Assert.IsNull(_bench.Menu);
    }

    [TestMethod]
    public void A_click_on_a_variant_types_it()
    {
        _bench.Open(E);
        _bench.Controller.OnPicked(2);

        Assert.AreEqual("1:ê", _bench.Typed);
        // The menu is gone, and a second click with it.
        _bench.Controller.OnPicked(2);
        Assert.AreEqual("1:ê", _bench.Typed);
    }

    [TestMethod]
    public void A_suggestion_takes_one_more_backspace()
    {
        _bench.HasSuggestion = true;
        _bench.Open(E);
        _bench.WaitForSuggestion();
        _bench.Press(VIRTUAL_KEY.VK_1);

        Assert.AreEqual("2:é", _bench.Typed);
    }

    [TestMethod]
    public void Another_window_closes_the_menu()
    {
        _bench.Open(E);
        _bench.Controller.OnForegroundChanged();

        Assert.IsNull(_bench.Menu);
    }

    [TestMethod]
    public void Nothing_happens_while_disabled()
    {
        _bench.Open(E);
        _bench.Controller.IsEnabled = false;
        Assert.IsNull(_bench.Menu);

        _bench.Release(E);
        _bench.Press(E);
        Assert.IsFalse(_bench.IsSearching);
    }

    // As when the session was locked with the key down.
    [TestMethod]
    public void A_key_whose_release_went_missing_works_again()
    {
        _bench.Press(E);
        _bench.FindNothing();
        _bench.Clock += 5000;
        _bench.Open(E);

        Assert.IsNotNull(_bench.Menu);
    }

    [TestMethod]
    public void A_failed_search_leaves_the_keyboard_working()
    {
        _bench.Press(E);
        _bench.Fail();

        Assert.IsNull(_bench.Menu);
        Assert.IsFalse(_bench.Repeat(E));
    }

    // Everything the controller talks to, with the test in charge of what is found and when.
    private sealed class Bench : ICaretFinder, IAccentMenu, IKeyboardState
    {
        public const int MenuX = 50;

        private readonly BlockingCollection<Action> _posted = [];
        private readonly ConcurrentDictionary<Keystroke, TaskCompletionSource<Anchor?>> _searches = new();
        private readonly ManualResetEventSlim _suggestionAsked = new();
        private TaskCompletionSource<Anchor?>? _search;

        public Bench() => Controller = new HoldController(this, this, this, () => Preferences.Parse(Config), Type, _posted.Add);

        public HoldController Controller { get; }
        public string Config { get; set; } = "[accents]\ne = é è ê\na = à â";
        public uint Clock { get; set; } = 1000;
        public string[]? Menu { get; private set; }
        public int Selected { get; private set; }
        public string Typed { get; private set; } = "";
        public bool HasSuggestion { get; set; }
        public bool HasJumped { get; private set; }
        public bool IsShortcutHeld { get; set; }
        public bool IsSearching => _search is not null;

        public event Action<int>? Picked { add { } remove { } }

        // Each returns whether the key was kept from the application.
        public bool Press(VIRTUAL_KEY key) => Send(key, isDown: true, afterMs: 500);
        public bool Repeat(VIRTUAL_KEY key) => Send(key, isDown: true, afterMs: 33);
        public bool Release(VIRTUAL_KEY key) => Send(key, isDown: false, afterMs: 33);
        public bool Tap(VIRTUAL_KEY key) => Press(key) & Release(key);

        public void Open(VIRTUAL_KEY key)
        {
            Press(key);
            Find();
        }

        public void Find() => Finish(search => search.SetResult(new Anchor(new PixelRect(10, 10, 11, 30), IsExact: true)));
        public void FindNothing() => Finish(search => search.SetResult(null));
        public void Fail() => Finish(search => search.SetException(new InvalidOperationException("as wanted by a test")));

        public void WaitForSuggestion()
        {
            _suggestionAsked.Wait();
            // The answer is stored right after it is given.
            SpinWait.SpinUntil(() => false, 50);
        }

        private bool Send(VIRTUAL_KEY key, bool isDown, uint afterMs) =>
            Controller.OnKey(new KeyEvent(key, ScanCode: 0, isDown, Clock += afterMs));

        private void Finish(Action<TaskCompletionSource<Anchor?>> end)
        {
            var search = _search!;
            _search = null;
            end(search);
            _posted.Take()();
        }

        private void Type(int characters, string replacement) => Typed = $"{characters}:{replacement}";

        Keystroke ICaretFinder.Press(char letter)
        {
            var key = new Keystroke(letter, default, Clock, new CaretHabits(),
                Task.FromResult<AnnouncedCaret.Reading?>(null), Task.FromResult<ScreenWatch?>(null));
            _searches[key] = _search = new TaskCompletionSource<Anchor?>();
            return key;
        }

        Anchor? ICaretFinder.Find(Keystroke key, int delayMs, CancellationToken released) => _searches[key].Task.GetAwaiter().GetResult();

        bool ICaretFinder.IsSuggestionSelected(Keystroke key)
        {
            _suggestionAsked.Set();
            return HasSuggestion;
        }

        void ICaretFinder.OnCaretJump() => HasJumped = true;

        void IAccentMenu.Open(Anchor anchor, IReadOnlyList<string> variants, double scale) => (Menu, Selected) = ([.. variants], -1);
        void IAccentMenu.Select(int index) => Selected = index;
        void IAccentMenu.Dismiss() => Menu = null;
        bool IAccentMenu.Covers(int x, int y) => x == MenuX;

        char? IKeyboardState.CharacterOf(KeyEvent key, FixedLayout? imposed) =>
            key.Key is >= VIRTUAL_KEY.VK_A and <= VIRTUAL_KEY.VK_Z ? (char)('a' + (key.Key - VIRTUAL_KEY.VK_A)) : null;
    }
}
