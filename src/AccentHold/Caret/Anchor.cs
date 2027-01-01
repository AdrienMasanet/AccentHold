using AccentHold.Display;

namespace AccentHold.Caret;

// Where the menu belongs: at the caret itself, or close by when the application keeps its caret to itself.
internal readonly record struct Anchor(PixelRect Caret, bool IsExact);
