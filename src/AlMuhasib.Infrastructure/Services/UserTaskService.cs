using System.IO;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Core.Models.Tasks;
using AlMuhasib.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AlMuhasib.Infrastructure.Services;

public class UserTaskService : IUserTaskService
{
    public const int MaxAttachmentBytes = 5 * 1024 * 1024;

    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp", ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".txt"
    };

    private readonly IDbContextFactory<AppDbContext> _contextFactory;
    private readonly ICurrentUserService _currentUserService;

    public UserTaskService(IDbContextFactory<AppDbContext> contextFactory, ICurrentUserService currentUserService)
    {
        _contextFactory = contextFactory;
        _currentUserService = currentUserService;
    }

    public async Task<IReadOnlyList<UserTask>> GetAllAsync()
    {
        var userId = RequireUserId();
        await using var context = await _contextFactory.CreateDbContextAsync();
        return await Visible(context, userId)
            .AsNoTracking()
            .Include(t => t.AssignedByUser)
            .Include(t => t.User)
            .Include(t => t.Assignees).ThenInclude(a => a.User)
            .OrderBy(t => t.Status == UserTaskStatus.Completed || t.Status == UserTaskStatus.Cancelled)
            .ThenBy(t => t.DueDate == null)
            .ThenBy(t => t.DueDate)
            .ThenByDescending(t => t.CreatedAt)
            .ToListAsync();
    }

    public Task<UserTask> CreateAsync(string title, string? details, DateTime? dueDate, UserTaskStatus status, int assignedToUserId) =>
        CreateDetailedAsync(new UserTaskDraft
        {
            Title = title,
            Details = details,
            DueDate = dueDate,
            Status = status,
            AssigneeUserIds = [assignedToUserId]
        });

    public async Task<UserTask> CreateDetailedAsync(UserTaskDraft draft)
    {
        var actorId = RequireUserId();
        ValidateDraft(draft);
        await using var context = await _contextFactory.CreateDbContextAsync();
        var assigneeIds = await NormalizeAssigneesAsync(context, draft.AssigneeUserIds);
        var names = await AssigneeNamesAsync(context, assigneeIds);

        var task = new UserTask
        {
            UserId = assigneeIds[0],
            AssignedByUserId = actorId,
            CreatedBy = ActorUserName(),
            CreatedAt = DateTime.UtcNow
        };
        ApplyDefinition(task, draft, assigneeIds[0]);
        task.LinkLabel = await ResolveLabelAsync(context, draft);
        task.Status = draft.Status;
        task.ProgressPercent = draft.Status == UserTaskStatus.Completed ? 100 : Math.Clamp(draft.ProgressPercent, 0, 100);
        if (draft.Status is UserTaskStatus.Completed or UserTaskStatus.Cancelled)
            task.NextReminderAt = null;
        else
            ScheduleReminder(task, DateTime.Now, resetNotices: true);

        foreach (var uid in assigneeIds)
        {
            task.Assignees.Add(new UserTaskAssignee
            {
                UserId = uid,
                CreatedAt = DateTime.UtcNow,
                CreatedBy = ActorUserName()
            });
        }

        task.Activities.Add(new UserTaskActivity
        {
            UserId = actorId,
            Kind = UserTaskActivityKind.Created,
            Message = $"أُنشئت المهمة وكُلّف بها {names}.",
            CreatedAt = DateTime.UtcNow,
            CreatedBy = ActorUserName()
        });

        await context.UserTasks.AddAsync(task);
        await context.SaveChangesAsync();

        await AddNoticesIfMissingAsync(
            context,
            task,
            assigneeIds.Where(id => id != actorId),
            UserTaskNoticeKind.Assigned,
            "assigned",
            "تكليف بمهمة",
            $"تم تكليفك بالمهمة: {task.Title}");
        await context.SaveChangesAsync();
        return task;
    }

    public async Task UpdateAsync(int id, string title, string? details, DateTime? dueDate, UserTaskStatus status)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var existing = await context.UserTasks.AsNoTracking()
            .Include(t => t.Assignees)
            .FirstOrDefaultAsync(t => t.Id == id)
            ?? throw new InvalidOperationException("المهمة غير موجودة.");

        if (!CanAccess(existing, RequireUserId()))
            throw new InvalidOperationException("ليست لديك صلاحية على هذه المهمة.");

        await UpdateDetailedAsync(id, new UserTaskDraft
        {
            Title = title,
            Details = details,
            StartDate = existing.StartDate,
            DueDate = dueDate,
            Status = status,
            Priority = existing.Priority,
            ProgressPercent = status == UserTaskStatus.Completed ? 100 : existing.ProgressPercent,
            Recurrence = existing.Recurrence,
            ReminderLeadDays = existing.ReminderLeadDays,
            LinkKind = existing.LinkKind,
            LinkedEntityId = existing.LinkKind switch
            {
                UserTaskLinkKind.Customer => existing.CustomerId,
                UserTaskLinkKind.Supplier => existing.SupplierId,
                UserTaskLinkKind.Invoice => existing.InvoiceId,
                _ => null
            },
            OperationReference = existing.OperationReference,
            AssigneeUserIds = RecipientIds(existing)
        });
    }

    public async Task UpdateDetailedAsync(int id, UserTaskDraft draft)
    {
        var actorId = RequireUserId();
        await using var context = await _contextFactory.CreateDbContextAsync();
        var task = await RequireTrackedAsync(context, id);
        var manage = CanManage(task, actorId);

        if (manage)
            ValidateDraft(draft);

        var oldStatus = task.Status;
        var oldProgress = task.ProgressPercent;
        var completedNow = false;

        if (manage)
        {
            var assigneeIds = await NormalizeAssigneesAsync(context, draft.AssigneeUserIds);
            var beforeIds = RecipientIds(task).OrderBy(x => x).ToArray();
            var dueChanged = task.DueDate?.Date != draft.DueDate?.Date;
            var definitionChanged = task.Title != draft.Title.Trim()
                || (task.Details ?? "") != (draft.Details?.Trim() ?? "")
                || task.StartDate?.Date != draft.StartDate?.Date
                || dueChanged
                || task.Priority != draft.Priority
                || task.Recurrence != draft.Recurrence
                || task.LinkKind != draft.LinkKind
                || task.OperationReference != (draft.LinkKind == UserTaskLinkKind.Operation ? draft.OperationReference?.Trim() : null);

            ApplyDefinition(task, draft, assigneeIds[0]);
            task.LinkLabel = await ResolveLabelAsync(context, draft);
            if (dueChanged)
            {
                task.DueSoonNotifiedAt = null;
                task.OverdueNotifiedAt = null;
            }

            if (task.DueDate is null || task.DueDate.Value.Date >= DateTime.Today)
                task.KeepInWorkflowWhenLate = false;

            SyncAssignees(context, task, assigneeIds);
            var afterIds = assigneeIds.OrderBy(x => x).ToArray();
            if (!beforeIds.SequenceEqual(afterIds))
            {
                var names = await AssigneeNamesAsync(context, assigneeIds);
                AddActivity(context, task.Id, actorId, UserTaskActivityKind.Assigned, $"أصبح التكليف: {names}.");
            }

            if (definitionChanged)
                AddActivity(context, task.Id, actorId, UserTaskActivityKind.Updated, "عُدّلت بيانات المهمة.");

            if (draft.Status is not (UserTaskStatus.Completed or UserTaskStatus.Cancelled))
                ScheduleReminder(task, DateTime.Now, resetNotices: dueChanged);
        }

        var newStatus = draft.Status;
        var newProgress = newStatus == UserTaskStatus.Completed ? 100 : Math.Clamp(draft.ProgressPercent, 0, 100);
        if (oldStatus != newStatus)
        {
            task.Status = newStatus;
            AddActivity(context, task.Id, actorId, UserTaskActivityKind.StatusChanged,
                $"تغيّرت الحالة من {UserTaskText.Status(oldStatus)} إلى {UserTaskText.Status(newStatus)}.");
            if (newStatus == UserTaskStatus.Completed)
            {
                task.ProgressPercent = 100;
                task.KeepInWorkflowWhenLate = false;
                task.NextReminderAt = null;
                completedNow = true;
                await QueueCompletedNoticesAsync(context, task, actorId);
            }
            else if (newStatus == UserTaskStatus.Cancelled)
            {
                task.KeepInWorkflowWhenLate = false;
                task.NextReminderAt = null;
            }
        }

        if (task.ProgressPercent != newProgress)
        {
            AddActivity(context, task.Id, actorId, UserTaskActivityKind.ProgressChanged,
                $"نسبة الإنجاز {oldProgress}% ← {newProgress}%.");
            task.ProgressPercent = newProgress;
        }

        task.UpdatedBy = ActorUserName();
        task.UpdatedAt = DateTime.UtcNow;
        await context.SaveChangesAsync();

        if (completedNow)
            await SpawnNextOccurrenceAsync(context, task, actorId);
    }

    public Task UpdateStatusAsync(int id, UserTaskStatus status) =>
        UpdatePlacementAsync(id, status, keepInWorkflowWhenLate: false);

    public async Task UpdatePlacementAsync(int id, UserTaskStatus status, bool keepInWorkflowWhenLate)
    {
        var actorId = RequireUserId();
        await using var context = await _contextFactory.CreateDbContextAsync();
        var task = await RequireTrackedAsync(context, id);
        var keep = status is UserTaskStatus.Completed or UserTaskStatus.Cancelled ? false : keepInWorkflowWhenLate;
        if (task.Status == status && task.KeepInWorkflowWhenLate == keep)
            return;

        var oldStatus = task.Status;
        task.Status = status;
        task.KeepInWorkflowWhenLate = keep;
        task.UpdatedBy = ActorUserName();
        task.UpdatedAt = DateTime.UtcNow;

        var completedNow = false;
        if (oldStatus != status)
        {
            AddActivity(context, task.Id, actorId, UserTaskActivityKind.StatusChanged,
                $"تغيّرت الحالة من {UserTaskText.Status(oldStatus)} إلى {UserTaskText.Status(status)}.");
            if (status == UserTaskStatus.Completed)
            {
                task.ProgressPercent = 100;
                task.NextReminderAt = null;
                completedNow = true;
                await QueueCompletedNoticesAsync(context, task, actorId);
            }
            else if (status == UserTaskStatus.Cancelled)
            {
                task.NextReminderAt = null;
            }
        }

        await context.SaveChangesAsync();
        if (completedNow)
            await SpawnNextOccurrenceAsync(context, task, actorId);
    }

    public async Task SetProgressAsync(int id, int progressPercent)
    {
        var actorId = RequireUserId();
        await using var context = await _contextFactory.CreateDbContextAsync();
        var task = await RequireTrackedAsync(context, id);
        var value = task.Status == UserTaskStatus.Completed ? 100 : Math.Clamp(progressPercent, 0, 100);
        if (task.ProgressPercent == value)
            return;

        var previous = task.ProgressPercent;
        task.ProgressPercent = value;
        task.UpdatedBy = ActorUserName();
        task.UpdatedAt = DateTime.UtcNow;
        AddActivity(context, task.Id, actorId, UserTaskActivityKind.ProgressChanged,
            $"نسبة الإنجاز {previous}% ← {value}%.");
        await context.SaveChangesAsync();
    }

    public async Task AddCommentAsync(int id, string body)
    {
        var actorId = RequireUserId();
        var text = body?.Trim() ?? "";
        if (text.Length == 0)
            throw new InvalidOperationException("اكتب التعليق أولاً.");
        if (text.Length > 2000)
            throw new InvalidOperationException("التعليق أطول من الحد المسموح.");

        await using var context = await _contextFactory.CreateDbContextAsync();
        await RequireTrackedAsync(context, id);
        AddActivity(context, id, actorId, UserTaskActivityKind.Comment, text);
        await context.SaveChangesAsync();
    }

    public async Task<UserTaskAttachmentInfo> AddAttachmentAsync(int id, string fileName, byte[] content)
    {
        var actorId = RequireUserId();
        if (content is null || content.Length == 0)
            throw new InvalidOperationException("الملف فارغ.");
        if (content.Length > MaxAttachmentBytes)
            throw new InvalidOperationException("حجم المرفق أكبر من 5 ميغابايت.");

        var safeName = Path.GetFileName(fileName);
        var ext = Path.GetExtension(safeName);
        if (string.IsNullOrWhiteSpace(safeName) || !AllowedExtensions.Contains(ext))
            throw new InvalidOperationException("نوع الملف غير مدعوم. استخدم صورة أو مستنداً (PDF أو Word أو Excel).");

        await using var context = await _contextFactory.CreateDbContextAsync();
        await RequireTrackedAsync(context, id);
        var row = new UserTaskAttachment
        {
            TaskId = id,
            FileName = safeName,
            ContentType = ContentTypeFor(ext),
            SizeBytes = content.Length,
            FileContent = content,
            CreatedAt = DateTime.UtcNow,
            CreatedBy = ActorUserName()
        };
        await context.UserTaskAttachments.AddAsync(row);
        AddActivity(context, id, actorId, UserTaskActivityKind.AttachmentAdded, $"أُرفق الملف: {safeName}");
        await context.SaveChangesAsync();
        return new UserTaskAttachmentInfo
        {
            Id = row.Id,
            FileName = row.FileName,
            ContentType = row.ContentType,
            SizeBytes = row.SizeBytes,
            CreatedAt = row.CreatedAt
        };
    }

    public async Task<(string FileName, byte[] Content)> GetAttachmentContentAsync(int attachmentId)
    {
        RequireUserId();
        await using var context = await _contextFactory.CreateDbContextAsync();
        var file = await context.UserTaskAttachments.FirstOrDefaultAsync(a => a.Id == attachmentId)
            ?? throw new InvalidOperationException("المرفق غير موجود.");
        await RequireTrackedAsync(context, file.TaskId);
        return (file.FileName, file.FileContent);
    }

    public async Task DeleteAttachmentAsync(int attachmentId)
    {
        var actorId = RequireUserId();
        await using var context = await _contextFactory.CreateDbContextAsync();
        var file = await context.UserTaskAttachments.FirstOrDefaultAsync(a => a.Id == attachmentId)
            ?? throw new InvalidOperationException("المرفق غير موجود.");
        await RequireTrackedAsync(context, file.TaskId);
        file.MarkSoftDeleted(ActorUserName());
        AddActivity(context, file.TaskId, actorId, UserTaskActivityKind.AttachmentRemoved, $"حُذف المرفق: {file.FileName}");
        await context.SaveChangesAsync();
    }

    public async Task<IReadOnlyList<UserTaskTimelineEntry>> GetTimelineAsync(int taskId)
    {
        RequireUserId();
        await using var context = await _contextFactory.CreateDbContextAsync();
        await RequireTrackedAsync(context, taskId);
        var rows = await context.UserTaskActivities.AsNoTracking()
            .Include(a => a.User)
            .Where(a => a.TaskId == taskId)
            .OrderByDescending(a => a.CreatedAt)
            .Take(200)
            .ToListAsync();

        return rows.Select(a => new UserTaskTimelineEntry
        {
            Id = a.Id,
            Kind = a.Kind,
            ActorName = Person(a.User),
            Message = a.Message,
            CreatedAt = a.CreatedAt
        }).ToList();
    }

    public async Task<IReadOnlyList<UserTaskAttachmentInfo>> GetAttachmentsAsync(int taskId)
    {
        RequireUserId();
        await using var context = await _contextFactory.CreateDbContextAsync();
        await RequireTrackedAsync(context, taskId);
        return await context.UserTaskAttachments.AsNoTracking()
            .Where(a => a.TaskId == taskId)
            .OrderByDescending(a => a.CreatedAt)
            .Select(a => new UserTaskAttachmentInfo
            {
                Id = a.Id,
                FileName = a.FileName,
                ContentType = a.ContentType,
                SizeBytes = a.SizeBytes,
                CreatedAt = a.CreatedAt
            })
            .ToListAsync();
    }

    public async Task<IReadOnlyList<TaskLinkOption>> SearchLinksAsync(UserTaskLinkKind kind, string? term)
    {
        RequireUserId();
        term = term?.Trim() ?? "";
        await using var context = await _contextFactory.CreateDbContextAsync();
        switch (kind)
        {
            case UserTaskLinkKind.Customer:
                return await context.Customers.AsNoTracking()
                    .Where(c => term == "" || c.Name.Contains(term) || (c.Phone != null && c.Phone.Contains(term)))
                    .OrderBy(c => c.Name)
                    .Take(20)
                    .Select(c => new TaskLinkOption { Id = c.Id, Label = c.Name })
                    .ToListAsync();
            case UserTaskLinkKind.Supplier:
                return await context.Suppliers.AsNoTracking()
                    .Where(s => term == "" || s.Name.Contains(term) || (s.Phone != null && s.Phone.Contains(term)))
                    .OrderBy(s => s.Name)
                    .Take(20)
                    .Select(s => new TaskLinkOption { Id = s.Id, Label = s.Name })
                    .ToListAsync();
            case UserTaskLinkKind.Invoice:
                return await context.Invoices.AsNoTracking()
                    .Where(i => term == "" || i.InvoiceNumber.Contains(term))
                    .OrderByDescending(i => i.Id)
                    .Take(20)
                    .Select(i => new TaskLinkOption { Id = i.Id, Label = "فاتورة " + i.InvoiceNumber })
                    .ToListAsync();
            default:
                return [];
        }
    }

    public async Task DeleteAsync(int id)
    {
        var userId = RequireUserId();
        await using var context = await _contextFactory.CreateDbContextAsync();
        var task = await RequireTrackedAsync(context, id);
        if (!CanAccess(task, userId))
            throw new InvalidOperationException("المهمة غير موجودة.");

        task.MarkSoftDeleted(ActorUserName());
        await context.SaveChangesAsync();
    }

    public async Task<int> GetPendingCountAsync()
    {
        var userId = RequireUserId();
        await using var context = await _contextFactory.CreateDbContextAsync();
        return await context.UserTasks.CountAsync(t =>
            t.Status != UserTaskStatus.Completed
            && t.Status != UserTaskStatus.Cancelled
            && (t.UserId == userId || t.Assignees.Any(a => a.UserId == userId)));
    }

    public async Task ProcessRemindersAsync()
    {
        if (_currentUserService.UserId is null)
            return;

        try
        {
            await using var context = await _contextFactory.CreateDbContextAsync();
            var now = DateTime.Now;
            var today = now.Date;
            var horizon = today.AddDays(14);
            var tasks = await context.UserTasks
                .Include(t => t.Assignees)
                .Where(t => t.Status != UserTaskStatus.Completed && t.Status != UserTaskStatus.Cancelled)
                .Where(t =>
                    (t.NextReminderAt != null && t.NextReminderAt <= now)
                    || (t.DueDate != null && t.DueDate < today && t.OverdueNotifiedAt == null)
                    || (t.DueDate != null && t.DueDate >= today && t.DueDate <= horizon && t.DueSoonNotifiedAt == null))
                .OrderBy(t => t.DueDate)
                .Take(80)
                .ToListAsync();

            foreach (var task in tasks)
            {
                try
                {
                    await ProcessOneReminderAsync(context, task, now, today);
                }
                catch (DbUpdateException)
                {
                    context.Entry(task).State = EntityState.Unchanged;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[UserTasks] reminder {task.Id}: {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[UserTasks] reminders skipped: {ex.Message}");
        }
    }

    public async Task<IReadOnlyList<UserTaskNoticeItem>> GetMyNoticesAsync(int take = 40)
    {
        if (_currentUserService.UserId is not int userId)
            return [];

        try
        {
            await using var context = await _contextFactory.CreateDbContextAsync();
            return await context.UserTaskNotices.AsNoTracking()
                .Where(n => n.RecipientUserId == userId)
                .OrderBy(n => n.IsRead)
                .ThenByDescending(n => n.CreatedAt)
                .Take(Math.Clamp(take, 1, 100))
                .Select(n => new UserTaskNoticeItem
                {
                    Id = n.Id,
                    TaskId = n.TaskId,
                    Kind = n.Kind,
                    Title = n.Title,
                    Message = n.Message,
                    IsRead = n.IsRead,
                    CreatedAt = n.CreatedAt
                })
                .ToListAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[UserTasks] notices skipped: {ex.Message}");
            return [];
        }
    }

    public async Task MarkNoticeReadAsync(int noticeId)
    {
        if (_currentUserService.UserId is not int userId)
            return;

        await using var context = await _contextFactory.CreateDbContextAsync();
        var notice = await context.UserTaskNotices
            .FirstOrDefaultAsync(n => n.Id == noticeId && n.RecipientUserId == userId);
        if (notice is null || notice.IsRead)
            return;

        notice.IsRead = true;
        notice.ReadAt = DateTime.UtcNow;
        await context.SaveChangesAsync();
    }

    public async Task MarkAllNoticesReadAsync()
    {
        if (_currentUserService.UserId is not int userId)
            return;

        await using var context = await _contextFactory.CreateDbContextAsync();
        var notices = await context.UserTaskNotices
            .Where(n => n.RecipientUserId == userId && !n.IsRead)
            .ToListAsync();
        if (notices.Count == 0)
            return;

        var now = DateTime.UtcNow;
        foreach (var notice in notices)
        {
            notice.IsRead = true;
            notice.ReadAt = now;
        }

        await context.SaveChangesAsync();
    }

    private async Task ProcessOneReminderAsync(AppDbContext context, UserTask task, DateTime now, DateTime today)
    {
        var recipients = RecipientIds(task);
        var isOverdue = task.DueDate.HasValue && task.DueDate.Value.Date < today;
        var lead = Math.Clamp(task.ReminderLeadDays, 0, 30);
        var dueSoon = task.DueDate.HasValue
            && !isOverdue
            && task.DueSoonNotifiedAt == null
            && today >= task.DueDate.Value.Date.AddDays(-lead);

        if (isOverdue && task.OverdueNotifiedAt == null)
        {
            await AddNoticesIfMissingAsync(
                context,
                task,
                recipients.Append(task.AssignedByUserId),
                UserTaskNoticeKind.Overdue,
                $"overdue-{task.DueDate:yyyyMMdd}",
                "مهمة متأخرة",
                $"تأخرت المهمة «{task.Title}» عن موعد {task.DueDate:yyyy/MM/dd}.");
            task.OverdueNotifiedAt = now;
        }
        else if (dueSoon)
        {
            await AddNoticesIfMissingAsync(
                context,
                task,
                recipients,
                UserTaskNoticeKind.DueSoon,
                $"duesoon-{task.DueDate:yyyyMMdd}",
                "اقترب موعد مهمة",
                $"اقترب موعد المهمة «{task.Title}» — الاستحقاق {task.DueDate:yyyy/MM/dd}.");
            task.DueSoonNotifiedAt = now;
        }

        if (task.NextReminderAt is DateTime next && next <= now)
        {
            if (task.Recurrence != UserTaskRecurrence.None)
            {
                await AddNoticesIfMissingAsync(
                    context,
                    task,
                    recipients,
                    UserTaskNoticeKind.Reminder,
                    $"reminder-{now:yyyyMMdd}",
                    "تذكير بمهمة",
                    $"تذكير: {task.Title}");
            }

            task.LastReminderAt = now;
            task.NextReminderAt = AdvanceReminder(task, now);
        }

        await context.SaveChangesAsync();
    }

    private async Task QueueCompletedNoticesAsync(AppDbContext context, UserTask task, int actorId)
    {
        var recipients = RecipientIds(task)
            .Append(task.AssignedByUserId)
            .Where(id => id != actorId);
        await AddNoticesIfMissingAsync(
            context,
            task,
            recipients,
            UserTaskNoticeKind.Completed,
            $"completed-{DateTime.UtcNow:yyyyMMddHHmmss}",
            "اكتملت مهمة",
            $"أُنجزت المهمة «{task.Title}» بواسطة {ActorName()}.");
    }

    private async Task SpawnNextOccurrenceAsync(AppDbContext context, UserTask source, int actorId)
    {
        if (source.Recurrence == UserTaskRecurrence.None || source.RecurrenceSpawned)
            return;

        source.RecurrenceSpawned = true;
        var next = new UserTask
        {
            UserId = source.UserId,
            AssignedByUserId = source.AssignedByUserId,
            Title = source.Title,
            Details = source.Details,
            Status = UserTaskStatus.Pending,
            Priority = source.Priority,
            StartDate = source.StartDate.HasValue ? Shift(source.StartDate.Value, source.Recurrence) : null,
            DueDate = Shift(source.DueDate ?? DateTime.Today, source.Recurrence),
            ProgressPercent = 0,
            Recurrence = source.Recurrence,
            ReminderLeadDays = source.ReminderLeadDays,
            LinkKind = source.LinkKind,
            CustomerId = source.CustomerId,
            SupplierId = source.SupplierId,
            InvoiceId = source.InvoiceId,
            OperationReference = source.OperationReference,
            LinkLabel = source.LinkLabel,
            CreatedAt = DateTime.UtcNow,
            CreatedBy = ActorUserName()
        };
        ScheduleReminder(next, DateTime.Now, resetNotices: true);

        foreach (var uid in RecipientIds(source))
        {
            next.Assignees.Add(new UserTaskAssignee
            {
                UserId = uid,
                CreatedAt = DateTime.UtcNow,
                CreatedBy = ActorUserName()
            });
        }

        next.Activities.Add(new UserTaskActivity
        {
            UserId = actorId,
            Kind = UserTaskActivityKind.Created,
            Message = "دورة جديدة بعد إكمال مهمة متكررة.",
            CreatedAt = DateTime.UtcNow,
            CreatedBy = ActorUserName()
        });

        context.UserTasks.Add(next);
        await context.SaveChangesAsync();

        await AddNoticesIfMissingAsync(
            context,
            next,
            RecipientIds(next).Where(id => id != actorId),
            UserTaskNoticeKind.Assigned,
            "assigned",
            "تكليف بمهمة",
            $"مهمة متكررة: {next.Title}");
        await context.SaveChangesAsync();
    }

    private IQueryable<UserTask> Visible(AppDbContext context, int userId)
    {
        var query = context.UserTasks.AsQueryable();
        if (IsAdmin())
            return query;

        return query.Where(t =>
            t.UserId == userId
            || t.AssignedByUserId == userId
            || t.Assignees.Any(a => a.UserId == userId));
    }

    private async Task<UserTask> RequireTrackedAsync(AppDbContext context, int id)
    {
        var userId = RequireUserId();
        var task = await context.UserTasks
            .Include(t => t.Assignees)
            .FirstOrDefaultAsync(t => t.Id == id)
            ?? throw new InvalidOperationException("المهمة غير موجودة.");

        if (!CanAccess(task, userId))
            throw new InvalidOperationException("ليست لديك صلاحية على هذه المهمة.");

        return task;
    }

    private bool CanAccess(UserTask task, int userId) =>
        IsAdmin()
        || task.UserId == userId
        || task.AssignedByUserId == userId
        || task.Assignees.Any(a => a.UserId == userId);

    private bool CanManage(UserTask task, int userId) =>
        IsAdmin() || task.AssignedByUserId == userId || task.UserId == userId;

    private bool IsAdmin() => _currentUserService.IsAdmin;

    private int RequireUserId()
    {
        if (_currentUserService.UserId is not int userId)
            throw new InvalidOperationException("المستخدم غير مسجل الدخول.");
        return userId;
    }

    private string ActorUserName() =>
        string.IsNullOrWhiteSpace(_currentUserService.Username) ? "system" : _currentUserService.Username;

    private string ActorName() =>
        string.IsNullOrWhiteSpace(_currentUserService.FullName)
            ? ActorUserName()
            : _currentUserService.FullName;

    private static string Person(User? user)
    {
        if (user is null)
            return "مستخدم";
        if (!string.IsNullOrWhiteSpace(user.FullName))
            return user.FullName;
        return string.IsNullOrWhiteSpace(user.Username) ? "مستخدم" : user.Username;
    }

    private static List<int> RecipientIds(UserTask task)
    {
        var ids = task.Assignees.Select(a => a.UserId).ToList();
        if (!ids.Contains(task.UserId))
            ids.Add(task.UserId);
        return ids.Distinct().ToList();
    }

    private static void ValidateDraft(UserTaskDraft draft)
    {
        if (string.IsNullOrWhiteSpace(draft.Title))
            throw new InvalidOperationException("يرجى إدخال عنوان المهمة.");
        if (draft.Title.Trim().Length > 300)
            throw new InvalidOperationException("عنوان المهمة أطول من الحد المسموح.");
        if (draft.StartDate.HasValue && draft.DueDate.HasValue && draft.StartDate.Value.Date > draft.DueDate.Value.Date)
            throw new InvalidOperationException("تاريخ البداية بعد موعد الإنجاز.");

        draft.ReminderLeadDays = Math.Clamp(draft.ReminderLeadDays, 0, 30);
        draft.ProgressPercent = Math.Clamp(draft.ProgressPercent, 0, 100);
        draft.LinkKind = draft.LinkKind;
        if (draft.LinkKind is UserTaskLinkKind.Customer or UserTaskLinkKind.Supplier or UserTaskLinkKind.Invoice
            && draft.LinkedEntityId is not > 0)
            throw new InvalidOperationException("اختر السجل المرتبط بالمهمة.");
        if (draft.LinkKind == UserTaskLinkKind.Operation && string.IsNullOrWhiteSpace(draft.OperationReference))
            throw new InvalidOperationException("اكتب وصف العملية المرتبطة، مثل جرد الرف أو تسديد مستحقات.");
    }

    private static void ApplyDefinition(UserTask task, UserTaskDraft draft, int primaryAssigneeId)
    {
        task.Title = draft.Title.Trim();
        task.Details = string.IsNullOrWhiteSpace(draft.Details) ? null : draft.Details.Trim();
        task.StartDate = draft.StartDate?.Date;
        task.DueDate = draft.DueDate?.Date;
        task.Priority = draft.Priority;
        task.Recurrence = draft.Recurrence;
        task.ReminderLeadDays = Math.Clamp(draft.ReminderLeadDays, 0, 30);
        task.UserId = primaryAssigneeId;
        task.LinkKind = draft.LinkKind;
        task.CustomerId = draft.LinkKind == UserTaskLinkKind.Customer ? draft.LinkedEntityId : null;
        task.SupplierId = draft.LinkKind == UserTaskLinkKind.Supplier ? draft.LinkedEntityId : null;
        task.InvoiceId = draft.LinkKind == UserTaskLinkKind.Invoice ? draft.LinkedEntityId : null;
        task.OperationReference = draft.LinkKind == UserTaskLinkKind.Operation
            ? draft.OperationReference?.Trim()
            : null;
    }

    private async Task<List<int>> NormalizeAssigneesAsync(AppDbContext context, IEnumerable<int> assigneeUserIds)
    {
        var ids = assigneeUserIds.Where(id => id > 0).Distinct().ToList();
        if (ids.Count == 0)
            throw new InvalidOperationException("يرجى اختيار موظف واحد على الأقل.");

        var active = await context.Users.AsNoTracking()
            .Where(u => ids.Contains(u.Id) && u.IsActive)
            .Select(u => u.Id)
            .ToListAsync();
        if (active.Count != ids.Count)
            throw new InvalidOperationException("أحد الموظفين المحددين غير موجود أو غير نشط.");

        return ids;
    }

    private static async Task<string> AssigneeNamesAsync(AppDbContext context, IReadOnlyList<int> ids)
    {
        var users = await context.Users.AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .Select(u => new { u.Id, u.FullName, u.Username })
            .ToListAsync();
        var names = ids.Select(id =>
        {
            var user = users.FirstOrDefault(u => u.Id == id);
            if (user is null)
                return "موظف";
            return string.IsNullOrWhiteSpace(user.FullName) ? user.Username : user.FullName;
        });
        return string.Join("، ", names);
    }

    private static void SyncAssignees(AppDbContext context, UserTask task, IReadOnlyList<int> ids)
    {
        var existing = task.Assignees.ToList();
        var desired = ids.ToHashSet();
        foreach (var row in existing.Where(a => !desired.Contains(a.UserId)))
            context.UserTaskAssignees.Remove(row);

        var current = existing.Select(a => a.UserId).ToHashSet();
        foreach (var uid in desired.Where(id => !current.Contains(id)))
        {
            var row = new UserTaskAssignee
            {
                TaskId = task.Id,
                UserId = uid,
                CreatedAt = DateTime.UtcNow,
                CreatedBy = task.UpdatedBy ?? task.CreatedBy
            };
            task.Assignees.Add(row);
        }
    }

    private static async Task<string?> ResolveLabelAsync(AppDbContext context, UserTaskDraft draft)
    {
        switch (draft.LinkKind)
        {
            case UserTaskLinkKind.Customer when draft.LinkedEntityId is int customerId:
                var customer = await context.Customers.AsNoTracking()
                    .Where(c => c.Id == customerId)
                    .Select(c => c.Name)
                    .FirstOrDefaultAsync();
                return customer ?? throw new InvalidOperationException("الزبون غير موجود.");
            case UserTaskLinkKind.Supplier when draft.LinkedEntityId is int supplierId:
                var supplier = await context.Suppliers.AsNoTracking()
                    .Where(s => s.Id == supplierId)
                    .Select(s => s.Name)
                    .FirstOrDefaultAsync();
                return supplier ?? throw new InvalidOperationException("المورد غير موجود.");
            case UserTaskLinkKind.Invoice when draft.LinkedEntityId is int invoiceId:
                var number = await context.Invoices.AsNoTracking()
                    .Where(i => i.Id == invoiceId)
                    .Select(i => i.InvoiceNumber)
                    .FirstOrDefaultAsync();
                return number is null ? throw new InvalidOperationException("الفاتورة غير موجودة.") : $"فاتورة {number}";
            case UserTaskLinkKind.Operation:
                return draft.OperationReference?.Trim();
            default:
                return null;
        }
    }

    private static void ScheduleReminder(UserTask task, DateTime now, bool resetNotices)
    {
        if (task.Status is UserTaskStatus.Completed or UserTaskStatus.Cancelled)
        {
            task.NextReminderAt = null;
            return;
        }

        if (resetNotices)
        {
            task.DueSoonNotifiedAt = null;
            task.OverdueNotifiedAt = null;
        }

        var today = now.Date;
        if (task.Recurrence == UserTaskRecurrence.None)
        {
            if (task.DueDate is null)
            {
                task.NextReminderAt = null;
                return;
            }

            var when = task.DueDate.Value.Date.AddDays(-Math.Clamp(task.ReminderLeadDays, 0, 30));
            if (when < today)
                when = today;
            task.NextReminderAt = when.AddHours(8);
            return;
        }

        var start = (task.StartDate ?? task.DueDate ?? today).Date;
        if (start < today)
            start = today;
        task.NextReminderAt = start.AddHours(8);
    }

    private static DateTime? AdvanceReminder(UserTask task, DateTime from)
    {
        if (task.Recurrence == UserTaskRecurrence.None)
            return null;

        var next = task.Recurrence switch
        {
            UserTaskRecurrence.Weekly => from.Date.AddDays(7),
            UserTaskRecurrence.Monthly => from.Date.AddMonths(1),
            _ => from.Date.AddDays(1)
        };
        return next.AddHours(8);
    }

    private static DateTime Shift(DateTime value, UserTaskRecurrence recurrence) => recurrence switch
    {
        UserTaskRecurrence.Weekly => value.AddDays(7),
        UserTaskRecurrence.Monthly => value.AddMonths(1),
        _ => value.AddDays(1)
    };

    private void AddActivity(AppDbContext context, int taskId, int userId, UserTaskActivityKind kind, string message)
    {
        context.UserTaskActivities.Add(new UserTaskActivity
        {
            TaskId = taskId,
            UserId = userId,
            Kind = kind,
            Message = message.Length > 2000 ? message[..2000] : message,
            CreatedAt = DateTime.UtcNow,
            CreatedBy = ActorUserName()
        });
    }

    private async Task AddNoticesIfMissingAsync(
        AppDbContext context,
        UserTask task,
        IEnumerable<int> recipients,
        UserTaskNoticeKind kind,
        string bucket,
        string title,
        string message)
    {
        if (task.Id <= 0)
            return;

        var key = bucket.Length > 40 ? bucket[..40] : bucket;
        foreach (var uid in recipients.Where(id => id > 0).Distinct())
        {
            var exists = await context.UserTaskNotices.AnyAsync(n =>
                n.TaskId == task.Id && n.RecipientUserId == uid && n.Kind == kind && n.Bucket == key);
            if (exists)
                continue;

            context.UserTaskNotices.Add(new UserTaskNotice
            {
                TaskId = task.Id,
                RecipientUserId = uid,
                Kind = kind,
                Bucket = key,
                Title = title.Length > 200 ? title[..200] : title,
                Message = message.Length > 500 ? message[..500] : message,
                CreatedAt = DateTime.UtcNow,
                CreatedBy = ActorUserName()
            });
        }
    }

    private static string ContentTypeFor(string extension) => extension.ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => "image/jpeg",
        ".png" => "image/png",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        ".bmp" => "image/bmp",
        ".pdf" => "application/pdf",
        ".txt" => "text/plain",
        ".doc" or ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        ".xls" or ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        _ => "application/octet-stream"
    };
}
