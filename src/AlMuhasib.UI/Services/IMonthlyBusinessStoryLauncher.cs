using AlMuhasib.Core.Models.MonthlyBusinessStory;

namespace AlMuhasib.UI.Services;

public interface IMonthlyBusinessStoryLauncher
{
    bool IsOpen { get; }

    /// <summary>يفتح قصة النشاط بملء الشاشة (يتحقق من الميزة والصلاحية).</summary>
    Task OpenAsync(
        DateTime? anchorDate = null,
        StoryPeriodKind? periodKind = null,
        StorySlideKind? startSlide = null);

    /// <summary>عند أول يوم من الشهر: يعرض قصة الشهر السابق مرة واحدة فقط للمخوَّل.</summary>
    Task<bool> TryAutoShowAfterLoginAsync();

    void Close();
}
