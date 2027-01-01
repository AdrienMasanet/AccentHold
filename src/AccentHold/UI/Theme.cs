using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace AccentHold.UI;

// The colours of the menu, following the light or dark mode and the accent colour of Windows.
internal static class Theme
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    // Where nothing is set, applications are light and the taskbar is dark.
    public static bool IsAppLight => Read("AppsUseLightTheme", unset: true);
    public static bool IsTaskbarLight => Read("SystemUsesLightTheme", unset: false);

    // The names are those the menu's markup refers to.
    public static void Apply(ResourceDictionary resources)
    {
        var isLight = IsAppLight;
        Set("SurfaceBrush", isLight ? Color.FromArgb(0xF2, 0xF9, 0xF9, 0xF9) : Color.FromArgb(0xF2, 0x2B, 0x2B, 0x2B));
        Set("BorderBrush", isLight ? Color.FromArgb(0x18, 0x00, 0x00, 0x00) : Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
        Set("ForegroundBrush", isLight ? Color.FromArgb(0xE6, 0x00, 0x00, 0x00) : Colors.White);
        Set("SubtleBrush", isLight ? Color.FromArgb(0x8C, 0x00, 0x00, 0x00) : Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF));
        Set("HoverBrush", isLight ? Color.FromArgb(0x17, 0x00, 0x00, 0x00) : Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF));
        Set("AccentBrush", SystemColors.AccentColor);

        void Set(string name, Color color)
        {
            if (resources[name] is SolidColorBrush known && known.Color == color) return;
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            resources[name] = brush;
        }
    }

    private static bool Read(string name, bool unset)
    {
        using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
        return key?.GetValue(name) is int value ? value != 0 : unset;
    }
}
