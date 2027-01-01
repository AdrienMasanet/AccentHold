using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace AccentHold.UI;

// One variant in the menu, with the digit that picks it.
internal sealed class AccentOption(string text, int index) : INotifyPropertyChanged
{
    private bool _isSelected;
    private bool _isHovered;

    public string Text { get; } = text;
    public int Index { get; } = index;

    // Past the tenth there is no digit left.
    public string Hint { get; } = index < 9 ? $"{index + 1}" : index == 9 ? "0" : "";

    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }
    public bool IsHovered { get => _isHovered; set => Set(ref _isHovered, value); }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Set(ref bool field, bool value, [CallerMemberName] string? name = null)
    {
        if (field == value) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
