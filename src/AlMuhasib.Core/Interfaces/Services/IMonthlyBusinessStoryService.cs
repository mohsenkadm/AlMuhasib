using AlMuhasib.Core.Models.MonthlyBusinessStory;

namespace AlMuhasib.Core.Interfaces.Services;

public interface IMonthlyBusinessStoryService
{
    /// <summary>
    /// يبني القصة. إن وُجد <paramref name="progress"/> يُبلَّغ بنسخة أولية سريعة
    /// (مبيعات/يومي/منتجات…) قبل اكتمال التقارير الأثقل.
    /// </summary>
    Task<MonthlyBusinessStoryResult> GetStoryAsync(
        MonthlyBusinessStoryQuery query,
        CancellationToken cancellationToken = default,
        IProgress<MonthlyBusinessStoryResult>? progress = null);

    void InvalidateCache();
}

/// <summary>نقطة خفيفة لمسح كاش القصة بعد تغيّر الفواتير.</summary>
public static class MonthlyBusinessStoryCacheHub
{
    public static Action? Invalidate { get; set; }
}
