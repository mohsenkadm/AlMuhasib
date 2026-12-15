using System.Windows.Media;
using MaterialDesignThemes.Wpf;

namespace AlMuhasib.UI.Models;

public sealed class SimpleLauncherTile
{
    public string PageKey { get; init; } = "";
    public string Title { get; init; } = "";
    public string ToolTip { get; init; } = "";
    public PackIconKind Icon { get; init; }
    public Brush Background { get; init; } = Brushes.Transparent;
    public bool CanOpen { get; init; }
}
