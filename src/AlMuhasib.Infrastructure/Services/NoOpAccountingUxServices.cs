using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Core.Models;
using AlMuhasib.Core.Models.Tasks;
using AlMuhasib.Core.Models.Ux;

namespace AlMuhasib.Infrastructure.Services;

/// <summary>
/// Stubs for accounting-only UX services still referenced by the shared shell in car contracts mode.
/// </summary>
public sealed class NoOpSmartAlertService : ISmartAlertService
{
    public Task<SmartAlertSummary> GetSummaryAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new SmartAlertSummary());
}

public sealed class NoOpUserTaskService : IUserTaskService
{
    public Task<IReadOnlyList<UserTask>> GetAllAsync() =>
        Task.FromResult<IReadOnlyList<UserTask>>(Array.Empty<UserTask>());

    public Task<UserTask> CreateAsync(string title, string? details, DateTime? dueDate, UserTaskStatus status, int assignedToUserId) =>
        Task.FromResult(new UserTask { Title = title, Details = details, DueDate = dueDate, Status = status, UserId = assignedToUserId });

    public Task UpdateAsync(int id, string title, string? details, DateTime? dueDate, UserTaskStatus status) =>
        Task.CompletedTask;

    public Task UpdateStatusAsync(int id, UserTaskStatus status) => Task.CompletedTask;

    public Task DeleteAsync(int id) => Task.CompletedTask;

    public Task<int> GetPendingCountAsync() => Task.FromResult(0);

    public Task<UserTask> CreateDetailedAsync(UserTaskDraft draft) =>
        Task.FromResult(new UserTask { Title = draft.Title, Details = draft.Details, DueDate = draft.DueDate, Status = draft.Status });

    public Task UpdateDetailedAsync(int id, UserTaskDraft draft) => Task.CompletedTask;

    public Task UpdatePlacementAsync(int id, UserTaskStatus status, bool keepInWorkflowWhenLate) => Task.CompletedTask;

    public Task SetProgressAsync(int id, int progressPercent) => Task.CompletedTask;

    public Task AddCommentAsync(int id, string body) => Task.CompletedTask;

    public Task<UserTaskAttachmentInfo> AddAttachmentAsync(int id, string fileName, byte[] content) =>
        Task.FromResult(new UserTaskAttachmentInfo { FileName = fileName, SizeBytes = content.LongLength });

    public Task<(string FileName, byte[] Content)> GetAttachmentContentAsync(int attachmentId) =>
        Task.FromResult<(string, byte[])>((string.Empty, []));

    public Task DeleteAttachmentAsync(int attachmentId) => Task.CompletedTask;

    public Task<IReadOnlyList<UserTaskTimelineEntry>> GetTimelineAsync(int taskId) =>
        Task.FromResult<IReadOnlyList<UserTaskTimelineEntry>>([]);

    public Task<IReadOnlyList<UserTaskAttachmentInfo>> GetAttachmentsAsync(int taskId) =>
        Task.FromResult<IReadOnlyList<UserTaskAttachmentInfo>>([]);

    public Task<IReadOnlyList<TaskLinkOption>> SearchLinksAsync(UserTaskLinkKind kind, string? term) =>
        Task.FromResult<IReadOnlyList<TaskLinkOption>>([]);

    public Task ProcessRemindersAsync() => Task.CompletedTask;

    public Task<IReadOnlyList<UserTaskNoticeItem>> GetMyNoticesAsync(int take = 40) =>
        Task.FromResult<IReadOnlyList<UserTaskNoticeItem>>([]);

    public Task MarkNoticeReadAsync(int noticeId) => Task.CompletedTask;

    public Task MarkAllNoticesReadAsync() => Task.CompletedTask;
}

public sealed class NoOpCustomerFollowUpService : ICustomerFollowUpService
{
    public Task<CustomerFollowUpSummary> GetSummaryAsync(int? assignedOrCreatedByUserId = null, CancellationToken cancellationToken = default) =>
        Task.FromResult(new CustomerFollowUpSummary());

    public Task<IReadOnlyList<CustomerFollowUpListItem>> SearchAsync(CustomerFollowUpQuery query, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<CustomerFollowUpListItem>>([]);

    public Task<IReadOnlyDictionary<int, int>> GetOpenCountsAsync(IReadOnlyCollection<int> customerIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<int, int>>(new Dictionary<int, int>());

    public Task<IReadOnlyList<CustomerFollowUpReminder>> GetDueRemindersAsync(DateTime now, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<CustomerFollowUpReminder>>([]);

    public Task<int> CreateAsync(CustomerFollowUpWriteModel model, CancellationToken cancellationToken = default) =>
        Task.FromResult(0);

    public Task UpdateAsync(int id, CustomerFollowUpWriteModel model, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task PostponeAsync(int id, DateTime reminderAt, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task CompleteAsync(int id, CustomerFollowUpDocumentKind documentKind, string? documentReference, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task CancelAsync(int id, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task DeleteAsync(int id, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<int> ConvertToTaskAsync(int id, CancellationToken cancellationToken = default) =>
        Task.FromResult(0);
}

public sealed class NoOpUserNoteService : IUserNoteService
{
    public Task<IReadOnlyList<UserNote>> GetAllAsync() =>
        Task.FromResult<IReadOnlyList<UserNote>>(Array.Empty<UserNote>());

    public Task<UserNote> CreateAsync(string? title = null) =>
        Task.FromResult(new UserNote { Title = title ?? string.Empty });

    public Task UpdateAsync(int id, string title, string content) => Task.CompletedTask;

    public Task DeleteAsync(int id) => Task.CompletedTask;
}

public sealed class NoOpCustomerStatementQuickService : ICustomerStatementQuickService
{
    public Task<CustomerQuickStatementResult> GetStatementAsync(int customerId, CancellationToken cancellationToken = default) =>
        Task.FromResult(new CustomerQuickStatementResult { CustomerId = customerId });

    public Task<string> ExportToPdfAsync(int customerId, string filePath, CancellationToken cancellationToken = default) =>
        Task.FromResult(filePath);

    public void Print(int customerId) { }
}
