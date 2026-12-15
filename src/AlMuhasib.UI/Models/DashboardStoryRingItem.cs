using AlMuhasib.Core.Models.MonthlyBusinessStory;
using MaterialDesignThemes.Wpf;

namespace AlMuhasib.UI.Models;

/// <summary>دائرة ستوري في لوحة التحكم — كل دائرة تمثّل شريحة إحصائية.</summary>
public sealed class DashboardStoryRingItem
{
    public required string Title { get; init; }
    public required PackIconKind Icon { get; init; }
    public required StorySlideKind SlideKind { get; init; }
    public string? AccentHex { get; init; }
    public bool IsSeen { get; init; }
}
