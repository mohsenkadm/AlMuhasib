using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AlMuhasib.UI.Models;

public partial class PosColorSwatch : ObservableObject
{
    public string? Key { get; init; }
    public string DisplayName { get; init; } = string.Empty;
    public Brush SwatchBrush { get; init; } = Brushes.Transparent;
    public bool IsDefault { get; init; }

    [ObservableProperty]
    private bool _isSelected;
}
