using System.Drawing;
using System.Drawing.Text;
using System.Windows.Forms;
using AccentHold.Configuration;
using AccentHold.Input;
using Microsoft.Win32;
using Windows.Win32;
using Windows.Win32.UI.WindowsAndMessaging;

namespace AccentHold.UI;

// The icon in the notification area, with everything there is to set.
internal sealed class TrayIcon : IDisposable
{
    private const int IconSize = 32;

    private readonly SettingsFile _settings;
    private readonly NotifyIcon _icon;

    public TrayIcon(SettingsFile settings, Action<bool> enable, Action quit)
    {
        _settings = settings;

        var enabled = new ToolStripMenuItem("Enabled") { Checked = true, CheckOnClick = true };
        enabled.CheckedChanged += (_, _) => enable(enabled.Checked);
        var startup = Item("Start with Windows", ToggleStartup);
        var layouts = new ToolStripMenuItem("Keyboard layout");

        var menu = new ContextMenuStrip();
        menu.Items.AddRange([enabled, startup, layouts, Item("Settings…", settings.OpenInEditor), Item("Reset settings…", Reset),
            new ToolStripSeparator(), Item("Quit", quit)]);
        menu.Opening += (_, _) =>
        {
            startup.Checked = StartupManager.IsEnabled;
            layouts.DropDownItems.Clear();
            layouts.DropDownItems.AddRange([.. LayoutItems()]);
        };
        // The list is filled on opening, but a submenu needs an entry to be given its arrow.
        layouts.DropDownItems.AddRange([.. LayoutItems()]);

        _icon = new NotifyIcon
        {
            Text = "AccentHold — hold a letter to accent it",
            ContextMenuStrip = menu,
            Icon = Draw(),
            Visible = true,
        };
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
    }

    private IEnumerable<ToolStripItem> LayoutItems()
    {
        var current = _settings.Current.Layout;
        yield return Item($"Automatic ({KeyboardLayout.CurrentName()})", () => _settings.SetLayout(Preferences.AutomaticLayout), current is null);
        yield return new ToolStripSeparator();
        foreach (var layout in FixedLayout.All)
            yield return Item(layout.Name, () => _settings.SetLayout(layout.Name.ToLowerInvariant()), layout == current);
    }

    // Whatever goes wrong with a file or a policy is worth telling the user, and nothing more.
    private static ToolStripMenuItem Item(string text, Action action, bool isChecked = false)
    {
        var item = new ToolStripMenuItem(text) { Checked = isChecked };
        item.Click += (_, _) =>
        {
            try { action(); }
            catch (Exception error)
            {
                ErrorLog.Write(error);
                MessageBox.Show(error.Message, "AccentHold", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        };
        return item;
    }

    private static void ToggleStartup() => StartupManager.IsEnabled = !StartupManager.IsEnabled;

    private void Reset()
    {
        var choice = MessageBox.Show(
            "Restore the default settings?\n\nYour current config.ini (delay, size, layout, accent table) will be overwritten.",
            "AccentHold", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (choice == DialogResult.Yes) _settings.Reset();
    }

    // The taskbar may have turned light or dark.
    private void OnPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category != UserPreferenceCategory.General) return;
        using var previous = _icon.Icon;
        _icon.Icon = Draw();
    }

    private static Icon Draw()
    {
        using var bitmap = new Bitmap(IconSize, IconSize);
        using var graphics = Graphics.FromImage(bitmap);
        using var font = new Font("Segoe UI Semibold", 22, GraphicsUnit.Pixel);
        using var centred = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        graphics.DrawString("é", font, Theme.IsTaskbarLight ? Brushes.Black : Brushes.White, new Rectangle(0, 0, IconSize, IconSize), centred);

        // The handle has to be freed by hand, so the icon kept is a copy.
        var handle = (HICON)bitmap.GetHicon();
        using var drawn = Icon.FromHandle(handle);
        var icon = (Icon)drawn.Clone();
        PInvoke.DestroyIcon(handle);
        return icon;
    }

    public void Dispose()
    {
        SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
        _icon.Visible = false;
        _icon.Dispose();
    }
}
