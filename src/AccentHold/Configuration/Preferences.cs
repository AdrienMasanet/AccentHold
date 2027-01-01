using System.Text;
using AccentHold.Accents;
using AccentHold.Input;

namespace AccentHold.Configuration;

// Everything the user can choose, as read from config.ini; a new instance replaces the old one on every change.
internal sealed record Preferences
{
    public const string General = "general";
    public const string LayoutKey = "layout";
    public const string AutomaticLayout = "auto";

    private const int DefaultDelayMs = 180;

    public int HoldDelayMs { get; private init; } = DefaultDelayMs;
    public double Scale { get; private init; } = 1.0;
    public AccentTable Accents { get; private init; } = new();

    // Null to follow Windows.
    public FixedLayout? Layout { get; private init; }

    public static Preferences Parse(string text)
    {
        var ini = Ini.Parse(text);
        var accents = new Dictionary<char, string[]>();
        foreach (var (key, value) in ini.Section("accents"))
        {
            var variants = value.Split([' ', ',', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (key.Length == 1 && variants.Length > 0) accents[key[0]] = variants;
        }
        var layout = ini.Get(General, LayoutKey);
        return new Preferences
        {
            HoldDelayMs = Math.Clamp(ini.GetInt(General, "hold_delay_ms", DefaultDelayMs), 50, 2000),
            Scale = Math.Clamp(ini.GetDouble(General, "scale", 1.0), 0.7, 2.5),
            Layout = FixedLayout.All.FirstOrDefault(l => l.Name.Equals(layout, StringComparison.OrdinalIgnoreCase)),
            Accents = new AccentTable(accents),
        };
    }

    // The file a new user starts from.
    public static string DefaultText()
    {
        var text = new StringBuilder($"""
            ; AccentHold configuration. Saved changes apply instantly, no restart needed.

            [{General}]
            ; Delay in milliseconds before the accent menu appears while holding a key (50-2000).
            hold_delay_ms = {DefaultDelayMs}

            ; Menu size multiplier: 1.0 is default, 1.5 is larger, 0.8 is smaller (0.7-2.5).
            scale = 1.0

            ; Keyboard layout: {AutomaticLayout} follows Windows, while {string.Join(", ", FixedLayout.All.Select(l => l.Name.ToLowerInvariant()))} impose one.
            {LayoutKey} = {AutomaticLayout}

            [accents]
            ; One character per line, then its variants in the order they are shown; add, edit or delete any line freely.

            """);
        foreach (var letters in new[] { true, false })
        {
            text.AppendLine();
            foreach (var (key, variants) in AccentTable.Defaults)
                if (char.IsLetter(key) == letters) text.AppendLine($"{key} = {string.Join(' ', variants)}");
        }
        return text.ToString().ReplaceLineEndings();
    }
}
