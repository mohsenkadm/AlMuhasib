using System.Windows;
using System.Windows.Media;
using AlMuhasib.Core.Entities;
using AlMuhasib.UI.Helpers;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AlMuhasib.UI.Models;

/// <summary>شريحة تصنيف في الكاشير — لون خلفية فقط بدون إطارات.</summary>
public partial class PosCategoryChip : ObservableObject
{
    public required Category Category { get; init; }
    public int Id => Category.Id;
    public string Name => Category.Name;
    public bool HasCustomColor => !string.IsNullOrWhiteSpace(Category.PosColorKey);

    [ObservableProperty]
    private Brush _chipBackground = Brushes.Transparent;

    [ObservableProperty]
    private Brush _chipSelectedBackground = Brushes.Transparent;

    public void RefreshThemeBrushes()
    {
        if (HasCustomColor)
        {
            var brushes = ProductPosColorHelper.ResolveCardBrushes(Category.PosColorKey);
            ChipBackground = brushes.Background;
            ChipSelectedBackground = brushes.HoverBackground;
            return;
        }

        ChipBackground = Application.Current?.TryFindResource("CardBrush") as Brush
                         ?? Brushes.Transparent;
        ChipSelectedBackground = Application.Current?.TryFindResource("PosAccentSurfaceBrush") as Brush
                                 ?? ChipBackground;
    }
}
