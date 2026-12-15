using AlMuhasib.Core.Models.Ux;

namespace AlMuhasib.Core.Interfaces.Services;

/// <summary>
/// مصدر مركزي لإعدادات الميزات المشتركة بين الحاسبات على نفس قاعدة البيانات.
/// الـ Cache المحلي للسرعة فقط — قاعدة البيانات هي المصدر الأساسي.
/// </summary>
public interface ISharedFeatureSettingsService
{
    bool IsReady { get; }
    long CurrentRevision { get; }
    SharedFeatureSettingsPayload Current { get; }
    BusinessFeatureFlags Flags { get; }

    event EventHandler? Changed;

    /// <summary>
    /// يحمّل من قاعدة البيانات. إن لم يوجد صف، يُنشأ من seed (عادة من التفضيلات المحلية لمرة واحدة).
    /// </summary>
    Task EnsureLoadedAsync(
        SharedFeatureSettingsPayload? seedFromLocal = null,
        CancellationToken cancellationToken = default);

    /// <summary>يحفظ الحمولة في قاعدة البيانات ويحدّث الـ Cache. يعيد false عند تعارض متزامن لم يُحل.</summary>
    Task<SharedFeatureSaveResult> SaveAsync(
        SharedFeatureSettingsPayload payload,
        CancellationToken cancellationToken = default);

    /// <summary>Polling خفيف: يعيد true إذا تغيّر Revision وحُدّث الـ Cache.</summary>
    Task<bool> TryRefreshAsync(CancellationToken cancellationToken = default);
}

public sealed class SharedFeatureSaveResult
{
    public bool Succeeded { get; init; }
    public bool HadConflict { get; init; }
    public long Revision { get; init; }
    public string? Message { get; init; }

    public static SharedFeatureSaveResult Ok(long revision) => new()
    {
        Succeeded = true,
        Revision = revision
    };

    public static SharedFeatureSaveResult Conflict(long revision, string message) => new()
    {
        Succeeded = false,
        HadConflict = true,
        Revision = revision,
        Message = message
    };

    public static SharedFeatureSaveResult Fail(string message) => new()
    {
        Succeeded = false,
        Message = message
    };
}
