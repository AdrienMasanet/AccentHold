using AccentHold.Caret;

namespace AccentHold.Holding;

// The menu as seen from a hold. Its members may be used from any thread, and never make it wait.
internal interface IAccentMenu
{
    // Raised with the index of the variant the user clicked, on a thread of the menu's own.
    event Action<int>? Picked;

    void Open(Anchor anchor, IReadOnlyList<string> variants, double scale);

    void Select(int index);

    void Dismiss();

    bool Covers(int x, int y);
}
