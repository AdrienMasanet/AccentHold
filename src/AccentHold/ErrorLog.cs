using System.IO;

namespace AccentHold;

// Unexpected errors end up in %LOCALAPPDATA%\AccentHold\error.log; nothing typed is ever part of them.
internal static class ErrorLog
{
    private const long MaxBytes = 256 * 1024;

    private static readonly Lock Gate = new();

    public static string Path { get; set; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AccentHold", "error.log");

    public static void Write(Exception? error)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
                // An error that keeps coming back must not fill the disk.
                if (new FileInfo(Path) is { Exists: true, Length: > MaxBytes }) File.Delete(Path);
                File.AppendAllText(Path, $"[{DateTime.Now:O}] {error}{Environment.NewLine}");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
