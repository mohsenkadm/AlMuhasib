using System.Text;
using AlMuhasib.Core;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Core.Models;
using AlMuhasib.Core.Models.Tasks;
using AlMuhasib.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AlMuhasib.Infrastructure.Services;

public class CustomerFollowUpService : ICustomerFollowUpService
{
    private const int SearchLimit = 300;

    private readonly IDbContextFactory<AppDbContext> _contextFactory;
    private readonly ICurrentUserService _currentUser;
    private readonly IUserTaskService _tasks;

    public CustomerFollowUpService(
        IDbContextFactory<AppDbContext> contextFactory,
        ICurrentUserService currentUser,
        IUserTaskService tasks)
    {
        _contextFactory = contextFactory;
        _currentUser = currentUser;
        _tasks = tasks;
    }

    public async Task<CustomerFollowUpSummary> GetSummaryAsync(
        int? assignedOrCreatedByUserId = null,
        CancellationToken cancellationToken = default)
    {
        await using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var query = context.CustomerFollowUps.AsNoTracking();
        if (assignedOrCreatedByUserId is int userId)
            query = query.Where(f => f.AssignedUserId == userId || f.CreatedByUserId == userId);

        var rows = await query
            .Select(f => new { f.Status, f.ReminderAt })
            .ToListAsync(cancellationToken);

        var now = DateTime.Now;
        var dueToday = 0;
        var overdue = 0;
        var upcoming = 0;
        var completed = 0;
        var withoutReminder = 0;

        foreach (var row in rows)
        {
            switch (CustomerFollowUpSchedule.Classify(row.Status, row.ReminderAt, now))
            {
                case CustomerFollowUpBucket.DueToday:
                    dueToday++;
                    break;
                case CustomerFollowUpBucket.Overdue:
                    overdue++;
                    break;
                case CustomerFollowUpBucket.Upcoming:
                    upcoming++;
                    break;
                case CustomerFollowUpBucket.Completed:
                    completed++;
                    break;
                case CustomerFollowUpBucket.NoReminder:
                    withoutReminder++;
                    break;
            }
        }

        return new CustomerFollowUpSummary
        {
            DueToday = dueToday,
            Overdue = overdue,
            Upcoming = upcoming,
            Completed = completed,
            WithoutReminder = withoutReminder
        };
    }

    public async Task<IReadOnlyList<CustomerFollowUpListItem>> SearchAsync(
        CustomerFollowUpQuery query,
        CancellationToken cancellationToken = default)
    {
        await using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var now = DateTime.Now;
        var today = now.Date;
        var tomorrow = today.AddDays(1);

        var rows = context.CustomerFollowUps.AsNoTracking();

        if (query.CustomerId is int customerId)
            rows = rows.Where(f => f.CustomerId == customerId);
        else if (!string.IsNullOrWhiteSpace(query.CustomerSearch))
        {
            var term = query.CustomerSearch.Trim();
            rows = rows.Where(f =>
                f.Customer.Name.Contains(term)
                || (f.Customer.Phone != null && f.Customer.Phone.Contains(term)));
        }

        if (query.AssignedUserId is int assigneeId)
            rows = rows.Where(f => f.AssignedUserId == assigneeId);

        if (query.Status is CustomerFollowUpStatus status)
            rows = rows.Where(f => f.Status == status);

        if (query.Kind is CustomerFollowUpKind kind)
            rows = rows.Where(f => f.Kind == kind);

        if (query.From is DateTime from)
        {
            var start = from.Date;
            rows = rows.Where(f => (f.ReminderAt ?? f.CreatedAt) >= start);
        }

        if (query.To is DateTime to)
        {
            var end = to.Date.AddDays(1);
            rows = rows.Where(f => (f.ReminderAt ?? f.CreatedAt) < end);
        }

        rows = query.Bucket switch
        {
            CustomerFollowUpBucket.Overdue => rows.Where(f =>
                (f.Status == CustomerFollowUpStatus.Open || f.Status == CustomerFollowUpStatus.Postponed)
                && f.ReminderAt != null && f.ReminderAt < today),
            CustomerFollowUpBucket.DueToday => rows.Where(f =>
                (f.Status == CustomerFollowUpStatus.Open || f.Status == CustomerFollowUpStatus.Postponed)
                && f.ReminderAt >= today && f.ReminderAt < tomorrow),
            CustomerFollowUpBucket.Upcoming => rows.Where(f =>
                (f.Status == CustomerFollowUpStatus.Open || f.Status == CustomerFollowUpStatus.Postponed)
                && f.ReminderAt >= tomorrow),
            CustomerFollowUpBucket.Completed => rows.Where(f => f.Status == CustomerFollowUpStatus.Completed),
            CustomerFollowUpBucket.Cancelled => rows.Where(f => f.Status == CustomerFollowUpStatus.Cancelled),
            CustomerFollowUpBucket.NoReminder => rows.Where(f =>
                (f.Status == CustomerFollowUpStatus.Open || f.Status == CustomerFollowUpStatus.Postponed)
                && f.ReminderAt == null),
            _ => rows
        };

        var items = await rows
            .OrderByDescending(f => f.ReminderAt ?? f.CreatedAt)
            .ThenByDescending(f => f.Id)
            .Take(SearchLimit)
            .Select(f => new CustomerFollowUpListItem
            {
                Id = f.Id,
                CustomerId = f.CustomerId,
                CustomerName = f.Customer.Name,
                CustomerPhone = f.Customer.Phone,
                Kind = f.Kind,
                Status = f.Status,
                Priority = f.Priority,
                Body = f.Body,
                ReminderAt = f.ReminderAt,
                AssignedUserId = f.AssignedUserId,
                AssignedUserName = f.AssignedUser.FullName,
                CreatedByUserId = f.CreatedByUserId,
                CreatedByName = f.CreatedByUser.FullName,
                UpdatedBy = f.UpdatedBy,
                DueAmount = f.DueAmount,
                DocumentKind = f.DocumentKind,
                DocumentReference = f.DocumentReference,
                LinkedUserTaskId = f.LinkedUserTaskId,
                CreatedAt = f.CreatedAt,
                CompletedAt = f.CompletedAt
            })
            .ToListAsync(cancellationToken);

        foreach (var item in items)
        {
            item.Bucket = CustomerFollowUpSchedule.Classify(item.Status, item.ReminderAt, now);
            if (string.IsNullOrWhiteSpace(item.AssignedUserName))
                item.AssignedUserName = "—";
            if (string.IsNullOrWhiteSpace(item.CreatedByName))
                item.CreatedByName = "—";
        }

        return items;
    }

    public async Task<IReadOnlyDictionary<int, int>> GetOpenCountsAsync(
        IReadOnlyCollection<int> customerIds,
        CancellationToken cancellationToken = default)
    {
        if (customerIds.Count == 0)
            return new Dictionary<int, int>();

        await using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var ids = customerIds.Distinct().ToArray();
        var rows = await context.CustomerFollowUps.AsNoTracking()
            .Where(f => ids.Contains(f.CustomerId)
                        && (f.Status == CustomerFollowUpStatus.Open
                            || f.Status == CustomerFollowUpStatus.Postponed))
            .GroupBy(f => f.CustomerId)
            .Select(g => new { CustomerId = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(r => r.CustomerId, r => r.Count);
    }

    public async Task<IReadOnlyList<CustomerFollowUpReminder>> GetDueRemindersAsync(
        DateTime now,
        CancellationToken cancellationToken = default)
    {
        await using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var today = now.Date;
        var rows = await context.CustomerFollowUps.AsNoTracking()
            .Where(f =>
                (f.Status == CustomerFollowUpStatus.Open || f.Status == CustomerFollowUpStatus.Postponed)
                && f.ReminderAt != null
                && f.ReminderAt <= now)
            .OrderBy(f => f.ReminderAt)
            .Select(f => new CustomerFollowUpReminder
            {
                Id = f.Id,
                CustomerName = f.Customer.Name,
                Body = f.Body,
                ReminderAt = f.ReminderAt!.Value,
                IsOverdueDay = f.ReminderAt < today,
                AssignedUserId = f.AssignedUserId,
                CreatedByUserId = f.CreatedByUserId,
                Kind = f.Kind
            })
            .ToListAsync(cancellationToken);

        return rows;
    }

    public async Task<int> CreateAsync(CustomerFollowUpWriteModel model, CancellationToken cancellationToken = default)
    {
        var userId = RequireUserId();
        ValidateWrite(model);
        await using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);
        await EnsureCustomerAndAssigneeAsync(context, model.CustomerId, model.AssignedUserId, cancellationToken);

        var followUp = new CustomerFollowUp
        {
            CustomerId = model.CustomerId,
            Kind = model.Kind,
            Status = CustomerFollowUpStatus.Open,
            Priority = model.Priority,
            Body = model.Body.Trim(),
            ReminderAt = model.ReminderAt is null ? null : CustomerFollowUpSchedule.NormalizeLocal(model.ReminderAt.Value),
            AssignedUserId = model.AssignedUserId,
            CreatedByUserId = userId,
            DueAmount = model.DueAmount,
            CreatedBy = _currentUser.Username,
            CreatedAt = DateTime.UtcNow
        };

        await context.CustomerFollowUps.AddAsync(followUp, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
        return followUp.Id;
    }

    public async Task UpdateAsync(int id, CustomerFollowUpWriteModel model, CancellationToken cancellationToken = default)
    {
        RequireUserId();
        ValidateWrite(model);
        await using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var followUp = await FindAsync(context, id, cancellationToken);
        EnsureEditable(followUp);
        await EnsureCustomerAndAssigneeAsync(context, model.CustomerId, model.AssignedUserId, cancellationToken);

        followUp.CustomerId = model.CustomerId;
        followUp.Kind = model.Kind;
        followUp.Priority = model.Priority;
        followUp.Body = model.Body.Trim();
        followUp.ReminderAt = model.ReminderAt is null ? null : CustomerFollowUpSchedule.NormalizeLocal(model.ReminderAt.Value);
        followUp.AssignedUserId = model.AssignedUserId;
        followUp.DueAmount = model.DueAmount;
        followUp.UpdatedBy = _currentUser.Username;
        followUp.UpdatedAt = DateTime.UtcNow;

        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task PostponeAsync(int id, DateTime reminderAt, CancellationToken cancellationToken = default)
    {
        RequireUserId();
        var normalized = CustomerFollowUpSchedule.NormalizeLocal(reminderAt);
        if (normalized <= DateTime.Now)
            throw new InvalidOperationException("اختر موعداً قادماً للتأجيل.");

        await using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var followUp = await FindAsync(context, id, cancellationToken);
        EnsureEditable(followUp);

        followUp.ReminderAt = normalized;
        followUp.Status = CustomerFollowUpStatus.Postponed;
        followUp.UpdatedBy = _currentUser.Username;
        followUp.UpdatedAt = DateTime.UtcNow;
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task CompleteAsync(
        int id,
        CustomerFollowUpDocumentKind documentKind,
        string? documentReference,
        CancellationToken cancellationToken = default)
    {
        var userId = RequireUserId();
        await using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var followUp = await FindAsync(context, id, cancellationToken);
        EnsureEditable(followUp);

        followUp.Status = CustomerFollowUpStatus.Completed;
        followUp.CompletedAt = DateTime.UtcNow;
        followUp.CompletedByUserId = userId;
        followUp.DocumentKind = documentKind;
        followUp.DocumentReference = documentKind == CustomerFollowUpDocumentKind.None
            || string.IsNullOrWhiteSpace(documentReference)
            ? null
            : documentReference.Trim();
        followUp.UpdatedBy = _currentUser.Username;
        followUp.UpdatedAt = DateTime.UtcNow;
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task CancelAsync(int id, CancellationToken cancellationToken = default)
    {
        RequireUserId();
        await using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var followUp = await FindAsync(context, id, cancellationToken);
        EnsureEditable(followUp);
        followUp.Status = CustomerFollowUpStatus.Cancelled;
        followUp.UpdatedBy = _currentUser.Username;
        followUp.UpdatedAt = DateTime.UtcNow;
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        RequireUserId();
        await using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var followUp = await FindAsync(context, id, cancellationToken);
        followUp.MarkSoftDeleted(_currentUser.Username);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<int> ConvertToTaskAsync(int id, CancellationToken cancellationToken = default)
    {
        RequireUserId();
        await using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var followUp = await context.CustomerFollowUps
            .Include(f => f.Customer)
            .FirstOrDefaultAsync(f => f.Id == id, cancellationToken)
            ?? throw new InvalidOperationException("المتابعة غير موجودة.");

        if (followUp.Status == CustomerFollowUpStatus.Cancelled)
            throw new InvalidOperationException("لا يمكن تحويل متابعة ملغاة إلى مهمة.");

        if (followUp.LinkedUserTaskId is int existingId)
            return existingId;

        var details = new StringBuilder();
        details.AppendLine(followUp.Body);
        details.Append("الزبون: ").AppendLine(followUp.Customer.Name);
        if (!string.IsNullOrWhiteSpace(followUp.Customer.Phone))
            details.Append("الهاتف: ").AppendLine(followUp.Customer.Phone);
        if (followUp.ReminderAt is DateTime reminder)
            details.Append("موعد التذكير: ").AppendLine(reminder.ToString("yyyy/MM/dd HH:mm"));
        if (followUp.DueAmount is > 0)
            details.Append("المبلغ المذكور: ").Append(followUp.DueAmount.Value.ToString("N0")).AppendLine(" د.ع");

        var title = $"{CustomerFollowUpText.Kind(followUp.Kind)} — {followUp.Customer.Name}";
        if (title.Length > 300)
            title = title[..300];

        var task = await _tasks.CreateDetailedAsync(new UserTaskDraft
        {
            Title = title,
            Details = details.ToString().Trim(),
            DueDate = followUp.ReminderAt?.Date,
            Status = UserTaskStatus.Pending,
            Priority = followUp.Priority switch
            {
                CustomerFollowUpPriority.Low => UserTaskPriority.Low,
                CustomerFollowUpPriority.High => UserTaskPriority.High,
                CustomerFollowUpPriority.Urgent => UserTaskPriority.Urgent,
                _ => UserTaskPriority.Normal
            },
            LinkKind = UserTaskLinkKind.Customer,
            LinkedEntityId = followUp.CustomerId,
            AssigneeUserIds = [followUp.AssignedUserId],
            ReminderLeadDays = 1
        });

        followUp.LinkedUserTaskId = task.Id;
        followUp.UpdatedBy = _currentUser.Username;
        followUp.UpdatedAt = DateTime.UtcNow;
        await context.SaveChangesAsync(cancellationToken);
        return task.Id;
    }

    private int RequireUserId() =>
        _currentUser.UserId ?? throw new InvalidOperationException("المستخدم غير مسجل الدخول.");

    private static void ValidateWrite(CustomerFollowUpWriteModel model)
    {
        if (model.CustomerId <= 0)
            throw new InvalidOperationException("اختر الزبون.");
        if (string.IsNullOrWhiteSpace(model.Body))
            throw new InvalidOperationException("اكتب تفاصيل الملاحظة أو المتابعة.");
        if (model.Body.Trim().Length > 2000)
            throw new InvalidOperationException("النص أطول من الحد المسموح (2000 حرف).");
        if (model.AssignedUserId <= 0)
            throw new InvalidOperationException("اختر الموظف المسؤول.");
        if (model.DueAmount is < 0)
            throw new InvalidOperationException("المبلغ لا يمكن أن يكون سالباً.");
    }

    private static async Task EnsureCustomerAndAssigneeAsync(
        AppDbContext context,
        int customerId,
        int assigneeId,
        CancellationToken cancellationToken)
    {
        var customerExists = await context.Customers.AnyAsync(c => c.Id == customerId, cancellationToken);
        if (!customerExists)
            throw new InvalidOperationException("الزبون غير موجود.");

        var assigneeExists = await context.Users.AnyAsync(u => u.Id == assigneeId && u.IsActive, cancellationToken);
        if (!assigneeExists)
            throw new InvalidOperationException("الموظف المحدد غير موجود أو غير نشط.");
    }

    private static async Task<CustomerFollowUp> FindAsync(
        AppDbContext context,
        int id,
        CancellationToken cancellationToken) =>
        await context.CustomerFollowUps.FirstOrDefaultAsync(f => f.Id == id, cancellationToken)
        ?? throw new InvalidOperationException("المتابعة غير موجودة.");

    private static void EnsureEditable(CustomerFollowUp followUp)
    {
        if (!CustomerFollowUpSchedule.IsActionable(followUp.Status))
            throw new InvalidOperationException("لا يمكن تعديل متابعة مكتملة أو ملغاة. أضف ملاحظة جديدة.");
    }
}
