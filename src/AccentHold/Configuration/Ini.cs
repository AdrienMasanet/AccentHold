using System.Globalization;

namespace AccentHold.Configuration;

// A small INI reader: [sections], key = value, and comments after ';' or '#'. Keys are case-sensitive.
internal sealed class Ini
{
    private readonly Dictionary<string, Dictionary<string, string>> _sections = new(StringComparer.OrdinalIgnoreCase);

    public static Ini Parse(string text)
    {
        var ini = new Ini();
        var keys = ini.Open("");
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (IsComment(line)) continue;
            if (IsHeader(line)) keys = ini.Open(NameOf(line));
            else if (TrySplit(line, out var key, out var value)) keys[key] = value;
        }
        return ini;
    }

    // The same text with one value changed, everything else kept as it was, comments included.
    public static string Set(string text, string section, string key, string value)
    {
        var lines = text.Split('\n').ToList();
        var current = "";
        var insertAt = -1;
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i].Trim();
            if (IsHeader(line)) current = NameOf(line);
            if (!current.Equals(section, StringComparison.OrdinalIgnoreCase) || IsComment(line)) continue;
            if (TrySplit(line, out var found, out _) && found == key)
            {
                lines[i] = $"{key} = {value}{LineEnd(lines[i])}";
                return string.Join('\n', lines);
            }
            insertAt = i + 1;
        }
        var entry = $"{key} = {value}{LineEnd(lines[0])}";
        if (insertAt >= 0) lines.Insert(insertAt, entry);
        else lines.InsertRange(0, [$"[{section}]{LineEnd(lines[0])}", entry, LineEnd(lines[0])]);
        return string.Join('\n', lines);
    }

    public IEnumerable<KeyValuePair<string, string>> Section(string section) =>
        _sections.TryGetValue(section, out var keys) ? keys : [];

    // Settings may carry a comment on their own line; accent lines may not, since ';' and '#' are fair variants.
    public string? Get(string section, string key) =>
        _sections.TryGetValue(section, out var keys) && keys.TryGetValue(key, out var value) ? value.Split(';', '#')[0].Trim() : null;

    public int GetInt(string section, string key, int fallback) =>
        int.TryParse(Get(section, key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : fallback;

    public double GetDouble(string section, string key, double fallback) =>
        double.TryParse(Get(section, key), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : fallback;

    private Dictionary<string, string> Open(string section)
    {
        if (!_sections.TryGetValue(section, out var keys)) _sections[section] = keys = new(StringComparer.Ordinal);
        return keys;
    }

    private static bool IsComment(string line) => line.Length == 0 || line[0] is ';' or '#';

    private static bool IsHeader(string line) => line.Length > 1 && line[0] == '[' && line[^1] == ']';

    private static string NameOf(string header) => header[1..^1].Trim();

    // The search starts after the first character, so that '=' can be a key itself, as in "= = ≠ ≈".
    private static bool TrySplit(string line, out string key, out string value)
    {
        var equals = line.Length > 1 ? line.IndexOf('=', 1) : -1;
        (key, value) = equals < 0 ? ("", "") : (line[..equals].Trim(), line[(equals + 1)..].Trim());
        return equals > 0;
    }

    private static string LineEnd(string line) => line.EndsWith('\r') ? "\r" : "";
}
