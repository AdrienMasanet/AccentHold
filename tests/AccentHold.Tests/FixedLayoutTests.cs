using AccentHold.Input;

namespace AccentHold.Tests;

[TestClass]
internal sealed class FixedLayoutTests
{
    // Scan codes of a few keys, named after what they type on a QWERTY keyboard.
    private const uint Two = 0x03, Q = 0x10, Y = 0x15, LeftBracket = 0x1A, A = 0x1E, Semicolon = 0x27, Z = 0x2C, Comma = 0x33, Slash = 0x35;

    [TestMethod]
    [DataRow(Q, 'q', 'a', 'q')]
    [DataRow(A, 'a', 'q', 'a')]
    [DataRow(Y, 'y', 'y', 'z')]
    [DataRow(Z, 'z', 'w', 'y')]
    [DataRow(Semicolon, ';', 'm', 'ö')]
    [DataRow(Two, '2', 'é', '2')]
    [DataRow(Slash, '/', '!', '-')]
    public void Each_layout_has_its_own_letters(uint key, char qwerty, char azerty, char qwertz)
    {
        Assert.AreEqual(qwerty, FixedLayout.Qwerty.CharacterAt(key, shift: false, caps: false));
        Assert.AreEqual(azerty, FixedLayout.Azerty.CharacterAt(key, shift: false, caps: false));
        Assert.AreEqual(qwertz, FixedLayout.Qwertz.CharacterAt(key, shift: false, caps: false));
    }

    [TestMethod]
    [DataRow(false, false, 'a')]
    [DataRow(true, false, 'A')]
    [DataRow(false, true, 'A')]
    [DataRow(true, true, 'a')]
    public void Shift_and_caps_lock_cancel_out(bool shift, bool caps, char expected) =>
        Assert.AreEqual(expected, FixedLayout.Azerty.CharacterAt(Q, shift, caps));

    [TestMethod]
    public void Caps_lock_shifts_symbols_on_AZERTY_but_not_on_QWERTY()
    {
        Assert.AreEqual('2', FixedLayout.Azerty.CharacterAt(Two, shift: false, caps: true));
        Assert.AreEqual('?', FixedLayout.Azerty.CharacterAt(0x32, shift: false, caps: true));
        Assert.AreEqual('2', FixedLayout.Qwerty.CharacterAt(Two, shift: false, caps: true));
        Assert.AreEqual(',', FixedLayout.Qwerty.CharacterAt(Comma, shift: false, caps: true));
    }

    [TestMethod]
    public void Dead_keys_and_keys_outside_the_letters_type_nothing()
    {
        Assert.IsNull(FixedLayout.Azerty.CharacterAt(LeftBracket, shift: false, caps: false));
        foreach (var key in new uint[] { 0x01, 0x0E, 0x0F, 0x1C, 0x39, 0x47, 0x52 })
            Assert.IsNull(FixedLayout.Azerty.CharacterAt(key, shift: false, caps: false));
    }

    [TestMethod]
    public void Every_letter_of_the_alphabet_is_there()
    {
        foreach (var layout in FixedLayout.All)
        {
            var letters = Enumerable.Range(0, 0x40).Select(key => layout.CharacterAt((uint)key, shift: false, caps: false));
            for (var letter = 'a'; letter <= 'z'; letter++) Assert.AreEqual(1, letters.Count(l => l == letter), $"{letter} on {layout.Name}");
        }
    }
}
