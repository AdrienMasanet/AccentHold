namespace AccentHold.Caret;

internal interface ICaretFinder
{
    // To be called before the letter reaches the application, which it may hold up for an instant.
    Keystroke Press(char letter);

    // Returns once the menu is due, or slightly later if need be; null when there is no caret or the key was let go.
    Anchor? Find(Keystroke key, int delayMs, CancellationToken released);

    // Whether the application completed the letter with a selected suggestion, as address bars do.
    bool IsSuggestionSelected(Keystroke key);

    // A key is about to move the caret away from the last letter.
    void OnCaretJump();
}
