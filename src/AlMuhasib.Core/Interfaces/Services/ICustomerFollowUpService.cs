using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Models;

namespace AlMuhasib.Core.Interfaces.Services;

public interface ICustomerFollowUpService
{
    Task<CustomerFollowUpSummary> GetSummaryAsync(int? assignedOrCreatedByUserId = null, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CustomerFollowUpListItem>> SearchAsync(CustomerFollowUpQuery query, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<int, int>> GetOpenCountsAsync(IReadOnlyCollection<int> customerIds, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CustomerFollowUpReminder>> GetDueRemindersAsync(DateTime now, CancellationToken cancellationToken = default);

    Task<int> CreateAsync(CustomerFollowUpWriteModel model, CancellationToken cancellationToken = default);

    Task UpdateAsync(int id, CustomerFollowUpWriteModel model, CancellationToken cancellationToken = default);

    Task PostponeAsync(int id, DateTime reminderAt, CancellationToken cancellationToken = default);

    Task CompleteAsync(int id, CustomerFollowUpDocumentKind documentKind, string? documentReference, CancellationToken cancellationToken = default);

    Task CancelAsync(int id, CancellationToken cancellationToken = default);

    Task DeleteAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>ينشئ مهمة في نظام المهام الحالي ويربطها بالمتابعة. لا ينشئ مهمة ثانية إن وُجد ربط.</summary>
    Task<int> ConvertToTaskAsync(int id, CancellationToken cancellationToken = default);
}
