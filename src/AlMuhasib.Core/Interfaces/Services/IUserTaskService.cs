using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Models.Tasks;

namespace AlMuhasib.Core.Interfaces.Services;

public interface IUserTaskService
{
    Task<IReadOnlyList<UserTask>> GetAllAsync();
    Task<UserTask> CreateAsync(string title, string? details, DateTime? dueDate, UserTaskStatus status, int assignedToUserId);
    Task UpdateAsync(int id, string title, string? details, DateTime? dueDate, UserTaskStatus status);
    Task UpdateStatusAsync(int id, UserTaskStatus status);
    Task DeleteAsync(int id);
    Task<int> GetPendingCountAsync();

    Task<UserTask> CreateDetailedAsync(UserTaskDraft draft);
    Task UpdateDetailedAsync(int id, UserTaskDraft draft);
    Task UpdatePlacementAsync(int id, UserTaskStatus status, bool keepInWorkflowWhenLate);
    Task SetProgressAsync(int id, int progressPercent);
    Task AddCommentAsync(int id, string body);
    Task<UserTaskAttachmentInfo> AddAttachmentAsync(int id, string fileName, byte[] content);
    Task<(string FileName, byte[] Content)> GetAttachmentContentAsync(int attachmentId);
    Task DeleteAttachmentAsync(int attachmentId);
    Task<IReadOnlyList<UserTaskTimelineEntry>> GetTimelineAsync(int taskId);
    Task<IReadOnlyList<UserTaskAttachmentInfo>> GetAttachmentsAsync(int taskId);
    Task<IReadOnlyList<TaskLinkOption>> SearchLinksAsync(UserTaskLinkKind kind, string? term);
    Task ProcessRemindersAsync();
    Task<IReadOnlyList<UserTaskNoticeItem>> GetMyNoticesAsync(int take = 40);
    Task MarkNoticeReadAsync(int noticeId);
    Task MarkAllNoticesReadAsync();
}
