namespace AccentHold.Input;

// A keyboard known by heart, for when what Windows says of the layout must be overruled.
internal sealed class FixedLayout
{
    // Transcribed from the tables of Windows' own kbdus, kbdfr and kbdgr; dead keys are left blank.
    public static readonly FixedLayout Qwerty = new("QWERTY", capsShiftsSymbols: false,
        ("1234567890-=", "!@#$%^&*()_+"),
        ("qwertyuiop[]", "QWERTYUIOP{}"),
        ("asdfghjkl;'", "ASDFGHJKL:\""),
        ("zxcvbnm,./", "ZXCVBNM<>?"));

    public static readonly FixedLayout Azerty = new("AZERTY", capsShiftsSymbols: true,
        ("&é\"'(-è_çà)=", "1234567890°+"),
        ("azertyuiop $", "AZERTYUIOP £"),
        ("qsdfghjklmù", "QSDFGHJKLM%"),
        ("wxcvbn,;:!", "WXCVBN?./§"));

    public static readonly FixedLayout Qwertz = new("QWERTZ", capsShiftsSymbols: true,
        ("1234567890ß ", "!\"§$%&/()=? "),
        ("qwertzuiopü+", "QWERTZUIOPÜ*"),
        ("asdfghjklöä", "ASDFGHJKLÖÄ"),
        ("yxcvbnm,.-", "YXCVBNM;:_"));

    public static readonly IReadOnlyList<FixedLayout> All = [Qwerty, Azerty, Qwertz];

    // Scan code of the first key of each row, from the digits down.
    private static readonly uint[] RowStarts = [0x02, 0x10, 0x1E, 0x2C];

    private readonly (string Plain, string Shifted)[] _rows;
    private readonly bool _capsShiftsSymbols;

    public string Name { get; }

    private FixedLayout(string name, bool capsShiftsSymbols, params (string, string)[] rows) =>
        (Name, _capsShiftsSymbols, _rows) = (name, capsShiftsSymbols, rows);

    public char? CharacterAt(uint scanCode, bool shift, bool caps)
    {
        for (var row = 0; row < _rows.Length; row++)
        {
            var (plain, shifted) = _rows[row];
            var column = (int)scanCode - (int)RowStarts[row];
            if (column < 0 || column >= plain.Length) continue;
            var isShifted = shift ^ (caps && (_capsShiftsSymbols || char.IsLetter(plain[column])));
            var character = isShifted ? shifted[column] : plain[column];
            return character == ' ' ? null : character;
        }
        return null;
    }
}
