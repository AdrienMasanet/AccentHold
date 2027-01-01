using System.Diagnostics;
using System.IO;

namespace AccentHold.Configuration;

// Keeps %APPDATA%\AccentHold\config.ini and the preferences in step, whoever edits the file.
internal sealed class SettingsFile : IDisposable
{
    // Editors write a file in several goes; it is read once they are done.
    private const int SettleMs = 150;
    private const int ReadAttempts = 5;

    private readonly string _path;
    private readonly FileSystemWatcher _watcher;
    private readonly Timer _reload;
    private volatile Preferences _current;

    public Preferences Current => _current;

    public SettingsFile(string? path = null)
    {
        _path = path ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AccentHold", "config.ini");
        var folder = Path.GetDirectoryName(_path)!;
        Directory.CreateDirectory(folder);
        if (!File.Exists(_path)) Write(Preferences.DefaultText());
        _current = Read() ?? new Preferences();

        _reload = new Timer(_ => Reload());
        _watcher = new FileSystemWatcher(folder, Path.GetFileName(_path));
        // Some editors replace the file instead of writing to it.
        _watcher.Changed += (_, _) => ReloadSoon();
        _watcher.Created += (_, _) => ReloadSoon();
        _watcher.Renamed += (_, _) => ReloadSoon();
        _watcher.EnableRaisingEvents = true;
    }

    public void SetLayout(string layout)
    {
        Write(Ini.Set(File.ReadAllText(_path), Preferences.General, Preferences.LayoutKey, layout));
        Reload();
    }

    public void Reset()
    {
        Write(Preferences.DefaultText());
        Reload();
    }

    public void OpenInEditor() => Process.Start(new ProcessStartInfo(_path) { UseShellExecute = true })?.Dispose();

    private void Write(string text) => File.WriteAllText(_path, text);

    private void ReloadSoon() => _reload.Change(SettleMs, Timeout.Infinite);

    private void Reload()
    {
        if (Read() is { } preferences) _current = preferences;
    }

    // Null when the file stays out of reach, in which case the preferences in use remain.
    private Preferences? Read()
    {
        for (var attempt = 1; ; attempt++)
        {
            try { return Preferences.Parse(File.ReadAllText(_path)); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                if (attempt == ReadAttempts)
                {
                    ErrorLog.Write(error);
                    return null;
                }
                Thread.Sleep(SettleMs);
            }
        }
    }

    public void Dispose()
    {
        _watcher.Dispose();
        _reload.Dispose();
    }
}
