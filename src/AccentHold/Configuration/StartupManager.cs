using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace AccentHold.Configuration;

// Starts AccentHold at sign-in, through the elevated task the installer may have registered or else the Run key.
internal static class StartupManager
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "AccentHold";

    public static bool IsEnabled
    {
        get => FindTask() is { } task ? (bool)task.Enabled : IsInRunKey();
        set
        {
            if (FindTask() is { } task) task.Enabled = value;
            else SetInRunKey(value);
        }
    }

    private static bool IsInRunKey()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(Name) is string;
    }

    private static void SetInRunKey(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) key.SetValue(Name, $"\"{Environment.ProcessPath}\"");
        else key.DeleteValue(Name, throwOnMissingValue: false);
    }

    // The Task Scheduler's own scripting object, which spares a schtasks.exe process for each question.
    private static dynamic? FindTask()
    {
        try
        {
            dynamic scheduler = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", throwOnError: true)!)!;
            scheduler.Connect();
            return scheduler.GetFolder(@"\").GetTask(Name);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or COMException) { return null; }
    }
}
