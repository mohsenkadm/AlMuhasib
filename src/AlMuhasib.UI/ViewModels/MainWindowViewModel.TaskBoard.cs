using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Models.Tasks;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.Models;
using AlMuhasib.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;

namespace AlMuhasib.UI.ViewModels;

public partial class MainWindowViewModel
{
    private DispatcherTimer? _taskNoticeTimer;
    private readonly HashSet<int> _toastedTaskNoticeIds = [];
    private bool _taskNoticePrimed;
    private bool _suppressTaskFilterRefresh;
    private readonly Dictionary<int, int> _taskPlacementVersion = new();
    private readonly Dictionary<int, Task> _taskPlacementTail = new();

    public ObservableCollection<UserTaskItem> KanbanNew { get; } = [];
    public ObservableCollection<UserTaskItem> KanbanInProgress { get; } = [];
    public ObservableCollection<UserTaskItem> KanbanOverdue { get; } = [];
    public ObservableCollection<UserTaskItem> KanbanCompleted { get; } = [];
    public ObservableCollection<UserTaskItem> KanbanCancelled { get; } = [];
    public ObservableCollection<TaskAssigneeItem> TaskFilterAssignees { get; } = [];
    public ObservableCollection<TaskLinkOption> LinkOptions { get; } = [];
    public ObservableCollection<TaskTimelineRow> TaskTimeline { get; } = [];
    public ObservableCollection<TaskAttachmentRow> TaskAttachments { get; } = [];

    public IReadOnlyList<TaskChoice<UserTaskStatus>> TaskStatusChoices { get; } =
    [
        new(UserTaskStatus.Pending, "جديدة"),
        new(UserTaskStatus.InProgress, "قيد التنفيذ"),
        new(UserTaskStatus.Completed, "مكتملة"),
        new(UserTaskStatus.Cancelled, "ملغاة")
    ];

    public IReadOnlyList<TaskChoice<UserTaskPriority>> TaskPriorityChoices { get; } =
    [
        new(UserTaskPriority.Low, "منخفضة"),
        new(UserTaskPriority.Normal, "عادية"),
        new(UserTaskPriority.High, "عالية"),
        new(UserTaskPriority.Urgent, "عاجلة")
    ];

    public IReadOnlyList<TaskChoice<UserTaskPriority?>> TaskPriorityFilters { get; } =
    [
        new(null, "كل الأولويات"),
        new(UserTaskPriority.Urgent, "عاجلة"),
        new(UserTaskPriority.High, "عالية"),
        new(UserTaskPriority.Normal, "عادية"),
        new(UserTaskPriority.Low, "منخفضة")
    ];

    public IReadOnlyList<TaskChoice<UserTaskRecurrence>> TaskRecurrenceChoices { get; } =
    [
        new(UserTaskRecurrence.None, "بدون تكرار"),
        new(UserTaskRecurrence.Daily, "يومي"),
        new(UserTaskRecurrence.Weekly, "أسبوعي"),
        new(UserTaskRecurrence.Monthly, "شهري")
    ];

    public IReadOnlyList<TaskChoice<UserTaskLinkKind>> TaskLinkChoices { get; } =
    [
        new(UserTaskLinkKind.None, "بدون ربط"),
        new(UserTaskLinkKind.Customer, "زبون"),
        new(UserTaskLinkKind.Supplier, "مورد"),
        new(UserTaskLinkKind.Invoice, "فاتورة"),
        new(UserTaskLinkKind.Operation, "عملية داخل النظام")
    ];

    public int[] ReminderLeadOptions { get; } = [0, 1, 2, 3, 7];

    [ObservableProperty] private bool _isTaskKanbanView = true;
    [ObservableProperty] private bool _isTaskEditorOpen;
    [ObservableProperty] private bool _canEditTaskDefinition = true;
    [ObservableProperty] private bool _isTaskEditorBusy;
    [ObservableProperty] private int _editingTaskId;
    [ObservableProperty] private string _editTaskTitle = string.Empty;
    [ObservableProperty] private string _editTaskDetails = string.Empty;
    [ObservableProperty] private DateTime? _editTaskStart;
    [ObservableProperty] private DateTime? _editTaskDue;
    [ObservableProperty] private double _editTaskProgress;
    [ObservableProperty] private int _editReminderLeadDays = 1;
    [ObservableProperty] private string _editOperationReference = string.Empty;
    [ObservableProperty] private string _editLinkSearch = string.Empty;
    [ObservableProperty] private string _editComment = string.Empty;
    [ObservableProperty] private string _taskSearchText = string.Empty;
    [ObservableProperty] private DateTime? _filterTaskFrom;
    [ObservableProperty] private DateTime? _filterTaskTo;
    [ObservableProperty] private int _newTaskCount;
    [ObservableProperty] private int _inProgressTaskCount;
    [ObservableProperty] private int _completedTaskCount;
    [ObservableProperty] private int _overdueTaskCount;
    [ObservableProperty] private int _averageTaskProgress;
    [ObservableProperty] private int _columnNewCount;
    [ObservableProperty] private int _columnProgressCount;
    [ObservableProperty] private int _columnOverdueCount;
    [ObservableProperty] private int _columnDoneCount;
    [ObservableProperty] private int _columnCancelledCount;
    [ObservableProperty] private TaskAssigneeItem? _selectedTaskFilterAssignee;
    [ObservableProperty] private TaskChoice<UserTaskStatus>? _selectedEditStatus;
    [ObservableProperty] private TaskChoice<UserTaskPriority>? _selectedEditPriority;
    [ObservableProperty] private TaskChoice<UserTaskRecurrence>? _selectedEditRecurrence;
    [ObservableProperty] private TaskChoice<UserTaskLinkKind>? _selectedEditLink;
    [ObservableProperty] private TaskChoice<UserTaskPriority?>? _selectedPriorityFilter;
    [ObservableProperty] private TaskLinkOption? _selectedLinkOption;

    public bool ShowTaskKanban => IsTaskKanbanView && !IsTaskEditorOpen;
    public bool ShowTaskList => !IsTaskKanbanView && !IsTaskEditorOpen;
    public bool ShowTaskToolbar => !IsTaskEditorOpen;
    public bool IsEditingExistingTask => EditingTaskId > 0;
    public string TaskEditorTitle => EditingTaskId > 0 ? "تعديل المهمة" : "مهمة جديدة";
    public string AverageProgressText => $"{AverageTaskProgress}%";
    public bool IsTaskManagerView => _currentUserService.IsAdmin;

    public UserTaskLinkKind EditLinkKind => SelectedEditLink?.Value ?? UserTaskLinkKind.None;
    public bool ShowTaskLinkSearch => EditLinkKind is UserTaskLinkKind.Customer or UserTaskLinkKind.Supplier or UserTaskLinkKind.Invoice;
    public bool ShowTaskOperationField => EditLinkKind == UserTaskLinkKind.Operation;
    public bool ShowLimitedTaskEdit => IsEditingExistingTask && !CanEditTaskDefinition;

    partial void OnIsTaskKanbanViewChanged(bool value) => NotifyTaskPanels();
    partial void OnIsTaskEditorOpenChanged(bool value) => NotifyTaskPanels();
    partial void OnEditingTaskIdChanged(int value)
    {
        OnPropertyChanged(nameof(IsEditingExistingTask));
        OnPropertyChanged(nameof(ShowLimitedTaskEdit));
    }

    partial void OnCanEditTaskDefinitionChanged(bool value) => OnPropertyChanged(nameof(ShowLimitedTaskEdit));
    partial void OnAverageTaskProgressChanged(int value) => OnPropertyChanged(nameof(AverageProgressText));

    partial void OnTaskSearchTextChanged(string value) => RebuildTaskViews();
    partial void OnFilterTaskFromChanged(DateTime? value) => RebuildTaskViews();
    partial void OnFilterTaskToChanged(DateTime? value) => RebuildTaskViews();
    partial void OnSelectedTaskFilterAssigneeChanged(TaskAssigneeItem? value) => RebuildTaskViews();
    partial void OnSelectedPriorityFilterChanged(TaskChoice<UserTaskPriority?>? value) => RebuildTaskViews();

    partial void OnSelectedEditLinkChanged(TaskChoice<UserTaskLinkKind>? value)
    {
        OnPropertyChanged(nameof(EditLinkKind));
        OnPropertyChanged(nameof(ShowTaskLinkSearch));
        OnPropertyChanged(nameof(ShowTaskOperationField));
        if (_suppressTaskFilterRefresh)
            return;
        LinkOptions.Clear();
        SelectedLinkOption = null;
        if (ShowTaskLinkSearch)
            _ = SearchTaskLinksAsync();
    }

    partial void OnEditLinkSearchChanged(string value)
    {
        if (ShowTaskLinkSearch && !_suppressTaskFilterRefresh)
            _ = SearchTaskLinksAsync();
    }

    private void NotifyTaskPanels()
    {
        OnPropertyChanged(nameof(ShowTaskKanban));
        OnPropertyChanged(nameof(ShowTaskList));
        OnPropertyChanged(nameof(ShowTaskToolbar));
        OnPropertyChanged(nameof(TaskEditorTitle));
        OnPropertyChanged(nameof(IsEditingExistingTask));
        OnPropertyChanged(nameof(ShowLimitedTaskEdit));
    }

    private void StartTaskNoticePoller()
    {
        if (_taskNoticeTimer is not null)
            return;

        _taskNoticeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(90) };
        _taskNoticeTimer.Tick += async (_, _) => await PollTaskNoticesAsync();
        _taskNoticeTimer.Start();
        _ = PollTaskNoticesAsync();
    }

    private void StopTaskNoticePoller()
    {
        if (_taskNoticeTimer is null)
            return;
        _taskNoticeTimer.Stop();
        _taskNoticeTimer = null;
        _toastedTaskNoticeIds.Clear();
        _taskNoticePrimed = false;
    }

    private async Task PollTaskNoticesAsync()
    {
        try
        {
            await _userTaskService.ProcessRemindersAsync();
            var notices = await _userTaskService.GetMyNoticesAsync();
            var unread = notices.Where(n => !n.IsRead).ToList();
            if (!_taskNoticePrimed)
            {
                foreach (var notice in unread)
                    _toastedTaskNoticeIds.Add(notice.Id);
                _taskNoticePrimed = true;
                return;
            }

            var fresh = unread.Where(n => !_toastedTaskNoticeIds.Contains(n.Id)).ToList();
            if (fresh.Count == 0)
            {
                if (IsTasksPanelOpen && !IsTaskEditorOpen)
                    await RefreshTasksAsync();
                return;
            }

            foreach (var notice in fresh)
                _toastedTaskNoticeIds.Add(notice.Id);

            var top = fresh.OrderByDescending(n => n.CreatedAt).First();
            if (fresh.Count == 1)
                _toast.ShowInfo(top.Message, top.Title);
            else
                _toast.ShowInfo(top.Message, $"{fresh.Count} تنبيهات مهام");

            _sound.Play(SoundEffect.Notification);
            await RefreshNotificationsAsync();
            if (IsTasksPanelOpen && !IsTaskEditorOpen)
                await RefreshTasksAsync();
        }
        catch
        {
            // التذكير لا يوقف العمل
        }
    }

    public async Task OpenTasksFromNotificationAsync(int? taskId)
    {
        CloseOtherPanelsForPersonalWorkspace();
        IsNotesPanelOpen = false;
        IsTasksPanelOpen = true;
        await RefreshTasksAsync();
        if (taskId is int id)
        {
            var item = Tasks.FirstOrDefault(t => t.Id == id);
            if (item is not null)
                await OpenTaskEditorAsync(item);
        }
    }

    private void EnsureTaskFilterDefaults()
    {
        SelectedPriorityFilter ??= TaskPriorityFilters[0];
    }

    private void RebuildFilterAssignees()
    {
        var selectedId = SelectedTaskFilterAssignee?.Id ?? 0;
        _suppressTaskFilterRefresh = true;
        TaskFilterAssignees.Clear();
        TaskFilterAssignees.Add(new TaskAssigneeItem { Id = 0, DisplayName = "كل الموظفين" });
        foreach (var user in TaskAssignees)
        {
            TaskFilterAssignees.Add(new TaskAssigneeItem
            {
                Id = user.Id,
                DisplayName = user.DisplayName
            });
        }

        SelectedTaskFilterAssignee = TaskFilterAssignees.FirstOrDefault(a => a.Id == selectedId)
            ?? TaskFilterAssignees.FirstOrDefault();
        _suppressTaskFilterRefresh = false;
    }

    private UserTaskItem MapUserTask(UserTask task)
    {
        var people = task.Assignees
            .Select(a => a.User)
            .Where(u => u is not null)
            .ToList();
        if (people.Count == 0 && task.User is not null)
            people.Add(task.User);

        var names = people
            .Select(PersonName)
            .Distinct()
            .ToList();
        var ids = task.Assignees.Select(a => a.UserId).Distinct().ToList();
        if (!ids.Contains(task.UserId))
            ids.Add(task.UserId);

        var current = _currentUserService.UserId;
        var assignedByOther = current.HasValue
            && ids.Contains(current.Value)
            && task.AssignedByUserId != current.Value;

        int? linkedId = task.LinkKind switch
        {
            UserTaskLinkKind.Customer => task.CustomerId,
            UserTaskLinkKind.Supplier => task.SupplierId,
            UserTaskLinkKind.Invoice => task.InvoiceId,
            _ => null
        };

        return new UserTaskItem
        {
            Id = task.Id,
            Title = task.Title,
            Details = task.Details,
            StartDate = task.StartDate,
            DueDate = task.DueDate,
            Status = task.Status,
            CreatedAt = task.CreatedAt,
            IsAssignedByOther = assignedByOther,
            AssignedByDisplayName = PersonName(task.AssignedByUser),
            PrimaryUserId = task.UserId,
            AssignedByUserId = task.AssignedByUserId,
            AssigneeIds = ids,
            AssigneesDisplay = names.Count == 0 ? "—" : string.Join("، ", names),
            Priority = task.Priority,
            Recurrence = task.Recurrence,
            ReminderLeadDays = task.ReminderLeadDays,
            LinkKind = task.LinkKind,
            LinkedEntityId = linkedId,
            OperationReference = task.OperationReference,
            LinkLabel = task.LinkLabel,
            ProgressPercent = task.Status == UserTaskStatus.Completed ? 100 : task.ProgressPercent,
            KeepInWorkflowWhenLate = task.KeepInWorkflowWhenLate
        };
    }

    private static string PersonName(User? user)
    {
        if (user is null)
            return "—";
        return string.IsNullOrWhiteSpace(user.FullName) ? user.Username : user.FullName;
    }

    private bool MatchesTaskBase(UserTaskItem task)
    {
        if (!string.IsNullOrWhiteSpace(TaskSearchText))
        {
            var query = TaskSearchText.Trim();
            var haystack = $"{task.Title} {task.Details} {task.AssigneesDisplay} {task.LinkLabel} {task.AssignedByDisplayName}";
            if (!haystack.Contains(query, StringComparison.OrdinalIgnoreCase))
                return false;
        }

        if (SelectedTaskFilterAssignee is { Id: > 0 } person && !task.AssigneeIds.Contains(person.Id))
            return false;

        if (SelectedPriorityFilter?.Value is UserTaskPriority priority && task.Priority != priority)
            return false;

        if (FilterTaskFrom.HasValue || FilterTaskTo.HasValue)
        {
            var day = (task.DueDate ?? task.StartDate ?? task.CreatedAt.ToLocalTime()).Date;
            if (FilterTaskFrom is DateTime from && day < from.Date)
                return false;
            if (FilterTaskTo is DateTime to && day > to.Date)
                return false;
        }

        return true;
    }

    private bool MatchesTaskStatus(UserTaskItem task) => SelectedTaskFilter switch
    {
        TaskFilterMode.Pending => task.BoardColumn == "Pending",
        TaskFilterMode.InProgress => task.BoardColumn == "InProgress",
        TaskFilterMode.Completed => task.Status == UserTaskStatus.Completed,
        TaskFilterMode.Cancelled => task.Status == UserTaskStatus.Cancelled,
        TaskFilterMode.Overdue => task.IsOverdue,
        _ => true
    };

    private void RebuildTaskViews()
    {
        if (_suppressTaskFilterRefresh)
            return;

        var scoped = Tasks.Where(MatchesTaskBase).ToList();
        var matched = scoped.Where(MatchesTaskStatus).ToList();
        ReplaceTasks(FilteredTasks, matched);
        ReplaceTasks(KanbanNew, matched.Where(t => t.BoardColumn == "Pending"));
        ReplaceTasks(KanbanInProgress, matched.Where(t => t.BoardColumn == "InProgress"));
        ReplaceTasks(KanbanOverdue, matched.Where(t => t.BoardColumn == "Overdue"));
        ReplaceTasks(KanbanCompleted, matched.Where(t => t.BoardColumn == "Completed"));
        ReplaceTasks(KanbanCancelled, matched.Where(t => t.BoardColumn == "Cancelled"));
        SyncColumnCounts();
        RefreshTaskMetrics();
    }

    private void RefreshTaskMetrics()
    {
        var scoped = Tasks.Where(MatchesTaskBase).ToList();
        NewTaskCount = scoped.Count(t => t.BoardColumn == "Pending");
        InProgressTaskCount = scoped.Count(t => t.BoardColumn == "InProgress");
        CompletedTaskCount = scoped.Count(t => t.Status == UserTaskStatus.Completed);
        OverdueTaskCount = scoped.Count(t => t.IsOverdue);
        var progressRows = scoped.Where(t => t.Status != UserTaskStatus.Cancelled).ToList();
        AverageTaskProgress = progressRows.Count == 0
            ? 0
            : (int)Math.Round(progressRows.Average(t => (double)t.ProgressPercent));
        HasFilteredTasks = FilteredTasks.Count > 0;
    }

    private void SyncColumnCounts()
    {
        ColumnNewCount = KanbanNew.Count;
        ColumnProgressCount = KanbanInProgress.Count;
        ColumnOverdueCount = KanbanOverdue.Count;
        ColumnDoneCount = KanbanCompleted.Count;
        ColumnCancelledCount = KanbanCancelled.Count;
    }

    private static void ReplaceTasks(ObservableCollection<UserTaskItem> target, IEnumerable<UserTaskItem> items)
    {
        target.Clear();
        foreach (var item in items)
            target.Add(item);
    }

    [RelayCommand]
    private void ShowTaskKanbanView() => IsTaskKanbanView = true;

    [RelayCommand]
    private void ShowTaskListView() => IsTaskKanbanView = false;

    [RelayCommand]
    private void ClearTaskFilters()
    {
        _suppressTaskFilterRefresh = true;
        TaskSearchText = string.Empty;
        FilterTaskFrom = null;
        FilterTaskTo = null;
        SelectedTaskFilter = TaskFilterMode.All;
        SelectedPriorityFilter = TaskPriorityFilters[0];
        SelectedTaskFilterAssignee = TaskFilterAssignees.FirstOrDefault();
        _suppressTaskFilterRefresh = false;
        RebuildTaskViews();
    }

    [RelayCommand]
    private void OpenNewTaskEditor() => OpenTaskEditor(null);

    [RelayCommand]
    private async Task OpenTaskEditorAsync(UserTaskItem? task)
    {
        if (task is null)
        {
            OpenTaskEditor(null);
            return;
        }

        OpenTaskEditor(task);
        await LoadTaskEditorExtrasAsync(task.Id);
    }

    private void OpenTaskEditor(UserTaskItem? task)
    {
        _suppressTaskFilterRefresh = true;
        EditingTaskId = task?.Id ?? 0;
        EditTaskTitle = task?.Title ?? string.Empty;
        EditTaskDetails = task?.Details ?? string.Empty;
        EditTaskStart = task?.StartDate;
        EditTaskDue = task?.DueDate;
        EditTaskProgress = task?.ProgressPercent ?? 0;
        var reminderLead = task?.ReminderLeadDays ?? 1;
        EditReminderLeadDays = ReminderLeadOptions.Contains(reminderLead) ? reminderLead : 1;
        EditOperationReference = task?.OperationReference ?? string.Empty;
        EditComment = string.Empty;
        EditLinkSearch = task?.LinkLabel ?? string.Empty;
        SelectedEditStatus = TaskStatusChoices.First(c => c.Value == (task?.Status ?? UserTaskStatus.Pending));
        SelectedEditPriority = TaskPriorityChoices.First(c => c.Value == (task?.Priority ?? UserTaskPriority.Normal));
        SelectedEditRecurrence = TaskRecurrenceChoices.First(c => c.Value == (task?.Recurrence ?? UserTaskRecurrence.None));
        SelectedEditLink = TaskLinkChoices.First(c => c.Value == (task?.LinkKind ?? UserTaskLinkKind.None));

        foreach (var assignee in TaskAssignees)
        {
            assignee.IsSelected = task is null
                ? assignee.Id == _currentUserService.UserId
                : task.AssigneeIds.Contains(assignee.Id);
        }

        LinkOptions.Clear();
        SelectedLinkOption = null;
        if (task?.LinkedEntityId is int linkedId && !string.IsNullOrWhiteSpace(task.LinkLabel))
        {
            var option = new TaskLinkOption { Id = linkedId, Label = task.LinkLabel };
            LinkOptions.Add(option);
            SelectedLinkOption = option;
        }

        var current = _currentUserService.UserId;
        CanEditTaskDefinition = task is null
            || _currentUserService.IsAdmin
            || (current.HasValue && (task.AssignedByUserId == current.Value || task.PrimaryUserId == current.Value));

        TaskTimeline.Clear();
        TaskAttachments.Clear();
        _suppressTaskFilterRefresh = false;
        OnPropertyChanged(nameof(ShowTaskLinkSearch));
        OnPropertyChanged(nameof(ShowTaskOperationField));
        OnPropertyChanged(nameof(EditLinkKind));
        NotifyTaskPanels();
        IsTaskEditorOpen = true;
    }

    private async Task LoadTaskEditorExtrasAsync(int taskId)
    {
        try
        {
            var timeline = await _userTaskService.GetTimelineAsync(taskId);
            var files = await _userTaskService.GetAttachmentsAsync(taskId);
            TaskTimeline.Clear();
            foreach (var entry in timeline)
            {
                TaskTimeline.Add(new TaskTimelineRow
                {
                    ActorName = entry.ActorName,
                    Message = entry.Message,
                    TimeDisplay = FormatUtc(entry.CreatedAt),
                    KindLabel = ActivityLabel(entry.Kind),
                    IconKind = ActivityIcon(entry.Kind)
                });
            }

            TaskAttachments.Clear();
            foreach (var file in files)
            {
                TaskAttachments.Add(new TaskAttachmentRow
                {
                    Id = file.Id,
                    FileName = file.FileName,
                    SizeDisplay = FormatSize(file.SizeBytes)
                });
            }
        }
        catch (Exception ex)
        {
            _toast.ShowError($"تعذر تحميل تفاصيل المهمة: {ex.Message}");
        }
    }

    [RelayCommand]
    private void CloseTaskEditor() => IsTaskEditorOpen = false;

    [RelayCommand]
    private Task DeleteEditingTaskAsync()
    {
        var item = Tasks.FirstOrDefault(t => t.Id == EditingTaskId);
        if (item is null)
            return Task.CompletedTask;
        return DeleteOpenTaskAsync(item);
    }

    private async Task DeleteOpenTaskAsync(UserTaskItem item)
    {
        await DeleteTaskCommand.ExecuteAsync(item);
        if (Tasks.All(t => t.Id != item.Id))
            IsTaskEditorOpen = false;
    }

    [RelayCommand]
    private async Task SaveTaskEditorAsync()
    {
        if (IsTaskEditorBusy)
            return;

        var draft = new UserTaskDraft
        {
            Title = EditTaskTitle,
            Details = EditTaskDetails,
            StartDate = EditTaskStart,
            DueDate = EditTaskDue,
            Status = SelectedEditStatus?.Value ?? UserTaskStatus.Pending,
            Priority = SelectedEditPriority?.Value ?? UserTaskPriority.Normal,
            ProgressPercent = (int)Math.Round(EditTaskProgress),
            Recurrence = SelectedEditRecurrence?.Value ?? UserTaskRecurrence.None,
            ReminderLeadDays = EditReminderLeadDays,
            LinkKind = SelectedEditLink?.Value ?? UserTaskLinkKind.None,
            LinkedEntityId = SelectedLinkOption?.Id,
            OperationReference = EditOperationReference,
            AssigneeUserIds = TaskAssignees.Where(a => a.IsSelected).Select(a => a.Id).ToList()
        };

        IsTaskEditorBusy = true;
        try
        {
            var completed = draft.Status == UserTaskStatus.Completed;
            if (EditingTaskId == 0)
                await _userTaskService.CreateDetailedAsync(draft);
            else
                await _userTaskService.UpdateDetailedAsync(EditingTaskId, draft);

            IsTaskEditorOpen = false;
            await RefreshTasksAsync();
            _sound.Play(completed ? SoundEffect.Success : SoundEffect.Click);
            _toast.ShowSuccess(EditingTaskId == 0 ? "تم حفظ المهمة وتكليف الموظفين." : "تم تحديث المهمة.");
        }
        catch (Exception ex)
        {
            _toast.ShowError(ex.Message);
        }
        finally
        {
            IsTaskEditorBusy = false;
        }
    }

    [RelayCommand]
    private async Task AddTaskCommentAsync()
    {
        if (EditingTaskId <= 0)
        {
            _toast.ShowWarning("احفظ المهمة أولاً ثم أضف التعليق.");
            return;
        }

        try
        {
            await _userTaskService.AddCommentAsync(EditingTaskId, EditComment);
            EditComment = string.Empty;
            await LoadTaskEditorExtrasAsync(EditingTaskId);
            _toast.ShowSuccess("أُضيف التعليق إلى السجل.");
        }
        catch (Exception ex)
        {
            _toast.ShowError(ex.Message);
        }
    }

    [RelayCommand]
    private async Task AddTaskAttachmentAsync()
    {
        if (EditingTaskId <= 0)
        {
            _toast.ShowWarning("احفظ المهمة أولاً ثم أرفق الملف.");
            return;
        }

        var dialog = new OpenFileDialog
        {
            Title = "إرفاق صورة أو مستند",
            Filter = "صور ومستندات|*.jpg;*.jpeg;*.png;*.gif;*.webp;*.bmp;*.pdf;*.doc;*.docx;*.xls;*.xlsx;*.txt"
        };
        if (dialog.ShowDialog() != true)
            return;

        try
        {
            var bytes = await File.ReadAllBytesAsync(dialog.FileName);
            await _userTaskService.AddAttachmentAsync(EditingTaskId, dialog.FileName, bytes);
            await LoadTaskEditorExtrasAsync(EditingTaskId);
            _toast.ShowSuccess("تم حفظ المرفق في قاعدة البيانات المشتركة.");
        }
        catch (Exception ex)
        {
            _toast.ShowError(ex.Message);
        }
    }

    [RelayCommand]
    private async Task OpenTaskAttachmentAsync(TaskAttachmentRow? row)
    {
        if (row is null)
            return;

        try
        {
            var (name, content) = await _userTaskService.GetAttachmentContentAsync(row.Id);
            var invalid = Path.GetInvalidFileNameChars();
            var safe = new string(name.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray());
            var dir = Path.Combine(Path.GetTempPath(), "AlMuhasib", "task-files");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, $"{row.Id}_{safe}");
            await File.WriteAllBytesAsync(path, content);
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _toast.ShowError(ex.Message);
        }
    }

    [RelayCommand]
    private async Task RemoveTaskAttachmentAsync(TaskAttachmentRow? row)
    {
        if (row is null)
            return;
        if (!BeautifulMessageDialog.ShowConfirm($"حذف المرفق «{row.FileName}»؟", "حذف مرفق"))
            return;

        try
        {
            await _userTaskService.DeleteAttachmentAsync(row.Id);
            await LoadTaskEditorExtrasAsync(EditingTaskId);
        }
        catch (Exception ex)
        {
            _toast.ShowError(ex.Message);
        }
    }

    public Task MoveTaskToColumnAsync(UserTaskItem item, string column)
    {
        if (item.BoardColumn == column)
            return Task.CompletedTask;

        var (status, keep) = column switch
        {
            "Pending" => (UserTaskStatus.Pending, item.IsOverdue),
            "InProgress" => (UserTaskStatus.InProgress, item.IsOverdue),
            "Overdue" => (item.Status is UserTaskStatus.Completed or UserTaskStatus.Cancelled
                ? UserTaskStatus.Pending
                : item.Status, false),
            "Completed" => (UserTaskStatus.Completed, false),
            "Cancelled" => (UserTaskStatus.Cancelled, false),
            _ => ((UserTaskStatus?)null, false)
        };

        if (status is not UserTaskStatus next)
            return Task.CompletedTask;

        var previousStatus = item.Status;
        var previousKeep = item.KeepInWorkflowWhenLate;
        var previousProgress = item.ProgressPercent;
        var fromColumn = item.BoardColumn;

        item.Status = next;
        item.KeepInWorkflowWhenLate = keep;
        if (next == UserTaskStatus.Completed)
            item.ProgressPercent = 100;

        if (item.BoardColumn != fromColumn)
        {
            if (item.JustMoved)
                item.JustMoved = false;
            MoveTaskCard(item, fromColumn);
            item.JustMoved = true;
        }

        item.JustCompleted = next == UserTaskStatus.Completed;
        RefreshTaskMetrics();
        AdjustMyPendingCount(item, previousStatus, next);
        _sound.Play(next == UserTaskStatus.Completed ? SoundEffect.Success : SoundEffect.Click);
        _ = ClearTaskMotionAsync(item);

        var version = _taskPlacementVersion.GetValueOrDefault(item.Id) + 1;
        _taskPlacementVersion[item.Id] = version;
        var previous = _taskPlacementTail.GetValueOrDefault(item.Id) ?? Task.CompletedTask;
        var operation = Dispatcher.CurrentDispatcher.InvokeAsync(
            () => PersistTaskPlacementAsync(
                previous, item, version, next, keep, previousStatus, previousKeep, previousProgress),
            DispatcherPriority.Background);
        _taskPlacementTail[item.Id] = operation.Task.Unwrap();
        return Task.CompletedTask;
    }

    private async Task PersistTaskPlacementAsync(
        Task previous,
        UserTaskItem item,
        int version,
        UserTaskStatus status,
        bool keep,
        UserTaskStatus previousStatus,
        bool previousKeep,
        int previousProgress)
    {
        try
        {
            await previous;
        }
        catch
        {
            // فشل الحفظ السابق عالج نفسه إن كان ما يزال آخر نقل.
        }

        if (_taskPlacementVersion.GetValueOrDefault(item.Id) != version)
            return;

        try
        {
            await _userTaskService.UpdatePlacementAsync(item.Id, status, keep);
            if (_taskPlacementVersion.GetValueOrDefault(item.Id) != version)
                return;
            if (status == UserTaskStatus.Completed && item.Recurrence != UserTaskRecurrence.None)
                await RefreshTasksAsync();
        }
        catch (Exception ex)
        {
            if (_taskPlacementVersion.GetValueOrDefault(item.Id) != version)
                return;

            var sitting = ColumnNameContaining(item);
            item.Status = previousStatus;
            item.KeepInWorkflowWhenLate = previousKeep;
            item.ProgressPercent = previousProgress;
            item.JustCompleted = previousStatus == UserTaskStatus.Completed;
            MoveTaskCard(item, sitting);
            RefreshTaskMetrics();
            AdjustMyPendingCount(item, status, previousStatus);
            _toast.ShowError(ex.Message);
        }
    }

    private void MoveTaskCard(UserTaskItem item, string fromColumn)
    {
        ColumnOf(fromColumn)?.Remove(item);

        if (MatchesTaskStatus(item))
        {
            var destination = ColumnOf(item.BoardColumn);
            if (destination is not null && !destination.Contains(item))
                destination.Insert(0, item);
            if (!FilteredTasks.Contains(item))
                FilteredTasks.Insert(0, item);
        }
        else
        {
            FilteredTasks.Remove(item);
        }

        SyncColumnCounts();
    }

    private ObservableCollection<UserTaskItem>? ColumnOf(string column) => column switch
    {
        "Pending" => KanbanNew,
        "InProgress" => KanbanInProgress,
        "Overdue" => KanbanOverdue,
        "Completed" => KanbanCompleted,
        "Cancelled" => KanbanCancelled,
        _ => null
    };

    private string ColumnNameContaining(UserTaskItem item)
    {
        if (KanbanNew.Contains(item))
            return "Pending";
        if (KanbanInProgress.Contains(item))
            return "InProgress";
        if (KanbanOverdue.Contains(item))
            return "Overdue";
        if (KanbanCompleted.Contains(item))
            return "Completed";
        if (KanbanCancelled.Contains(item))
            return "Cancelled";
        return item.BoardColumn;
    }

    private void AdjustMyPendingCount(UserTaskItem item, UserTaskStatus from, UserTaskStatus to)
    {
        if (_currentUserService.UserId is not int me)
            return;
        if (item.PrimaryUserId != me && !item.AssigneeIds.Contains(me))
            return;

        var fromOpen = from is not UserTaskStatus.Completed and not UserTaskStatus.Cancelled;
        var toOpen = to is not UserTaskStatus.Completed and not UserTaskStatus.Cancelled;
        if (fromOpen == toOpen)
            return;

        PendingTaskCount = Math.Max(0, PendingTaskCount + (toOpen ? 1 : -1));
    }

    private async Task ClearTaskMotionAsync(UserTaskItem item)
    {
        await Task.Delay(480);
        item.JustMoved = false;
        item.JustCompleted = false;
    }

    [RelayCommand]
    private Task CompleteTaskAsync(UserTaskItem? task)
    {
        if (task is null)
            return Task.CompletedTask;
        var column = task.Status == UserTaskStatus.Completed ? "Pending" : "Completed";
        return MoveTaskToColumnAsync(task, column);
    }

    private async Task SearchTaskLinksAsync()
    {
        if (!ShowTaskLinkSearch)
            return;

        try
        {
            var kind = EditLinkKind;
            var term = EditLinkSearch;
            var options = await _userTaskService.SearchLinksAsync(kind, term);
            if (kind != EditLinkKind || term != EditLinkSearch)
                return;

            var selectedId = SelectedLinkOption?.Id;
            LinkOptions.Clear();
            foreach (var option in options)
                LinkOptions.Add(option);
            if (selectedId is int id)
                SelectedLinkOption = LinkOptions.FirstOrDefault(o => o.Id == id);
        }
        catch (Exception ex)
        {
            _toast.ShowError(ex.Message);
        }
    }

    private static string FormatUtc(DateTime value)
    {
        var utc = value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);
        return utc.ToLocalTime().ToString("yyyy/MM/dd HH:mm");
    }

    private static string FormatSize(long bytes)
    {
        if (bytes < 1024)
            return $"{bytes} بايت";
        if (bytes < 1024 * 1024)
            return $"{bytes / 1024.0:0.#} ك.ب";
        return $"{bytes / (1024.0 * 1024):0.#} م.ب";
    }

    private static string ActivityLabel(UserTaskActivityKind kind) => kind switch
    {
        UserTaskActivityKind.Created => "إنشاء",
        UserTaskActivityKind.Updated => "تعديل",
        UserTaskActivityKind.StatusChanged => "الحالة",
        UserTaskActivityKind.Comment => "تعليق",
        UserTaskActivityKind.AttachmentAdded => "مرفق",
        UserTaskActivityKind.AttachmentRemoved => "حذف مرفق",
        UserTaskActivityKind.ProgressChanged => "الإنجاز",
        UserTaskActivityKind.Assigned => "تكليف",
        _ => "تحديث"
    };

    private static string ActivityIcon(UserTaskActivityKind kind) => kind switch
    {
        UserTaskActivityKind.Created => "PlusCircleOutline",
        UserTaskActivityKind.StatusChanged => "SwapHorizontal",
        UserTaskActivityKind.Comment => "ClipboardTextOutline",
        UserTaskActivityKind.AttachmentAdded or UserTaskActivityKind.AttachmentRemoved => "Paperclip",
        UserTaskActivityKind.ProgressChanged => "ProgressCheck",
        UserTaskActivityKind.Assigned => "AccountArrowRight",
        _ => "PencilOutline"
    };
}
