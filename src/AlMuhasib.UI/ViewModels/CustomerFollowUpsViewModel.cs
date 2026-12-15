using System.Collections.ObjectModel;
using System.Globalization;
using AlMuhasib.Core;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Core.Models;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.Models;
using AlMuhasib.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MaterialDesignThemes.Wpf;
using Microsoft.Extensions.DependencyInjection;

namespace AlMuhasib.UI.ViewModels;

public partial class CustomerFollowUpsViewModel : ViewModelBase
{
    private readonly ICustomerFollowUpService _followUps;
    private readonly IAuthService _auth;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUserService _currentUser;
    private readonly IServiceProvider _services;
    private readonly ObservableCollection<Customer> _allCustomers = [];
    private int? _editingId;
    private int? _highlightId;

    public ObservableCollection<CustomerFollowUpListItem> Rows { get; } = [];
    public ObservableCollection<Customer> FilteredCustomers { get; } = [];
    public ObservableCollection<Customer> EditorCustomers { get; } = [];
    public ObservableCollection<TaskAssigneeItem> AssigneeFilters { get; } = [];
    public ObservableCollection<TaskAssigneeItem> EditorAssignees { get; } = [];
    public ObservableCollection<FollowUpBucketOption> BucketOptions { get; } = [];
    public ObservableCollection<FollowUpStatusOption> StatusOptions { get; } = [];
    public ObservableCollection<FollowUpKindOption> KindFilters { get; } = [];
    public ObservableCollection<FollowUpKindOption> KindOptions { get; } = [];
    public ObservableCollection<FollowUpPriorityOption> PriorityOptions { get; } = [];
    public ObservableCollection<FollowUpDocumentOption> DocumentOptions { get; } = [];

    [ObservableProperty] private string _dueTodayText = "0";
    [ObservableProperty] private string _overdueText = "0";
    [ObservableProperty] private string _upcomingText = "0";
    [ObservableProperty] private string _completedText = "0";
    [ObservableProperty] private string _withoutReminderText = "";
    [ObservableProperty] private string _limitHint = "";
    [ObservableProperty] private bool _hasRows;

    [ObservableProperty] private string _filterCustomerSearch = "";
    [ObservableProperty] private Customer? _selectedFilterCustomer;
    [ObservableProperty] private TaskAssigneeItem? _selectedAssigneeFilter;
    [ObservableProperty] private FollowUpBucketOption? _selectedBucket;
    [ObservableProperty] private FollowUpStatusOption? _selectedStatus;
    [ObservableProperty] private FollowUpKindOption? _selectedKindFilter;
    [ObservableProperty] private DateTime? _filterFrom;
    [ObservableProperty] private DateTime? _filterTo;

    [ObservableProperty] private bool _isEditorOpen;
    [ObservableProperty] private string _editorTitle = "ملاحظة سريعة";
    [ObservableProperty] private string _editorError = "";
    [ObservableProperty] private string _editorCustomerSearch = "";
    [ObservableProperty] private Customer? _selectedEditorCustomer;
    [ObservableProperty] private FollowUpKindOption? _selectedKind;
    [ObservableProperty] private FollowUpPriorityOption? _selectedPriority;
    [ObservableProperty] private string _editBody = "";
    [ObservableProperty] private string _editAmount = "";
    [ObservableProperty] private DateTime? _editReminderDate;
    [ObservableProperty] private DateTime? _editReminderTime;
    [ObservableProperty] private TaskAssigneeItem? _selectedEditorAssignee;

    [ObservableProperty] private bool _isPostponeOpen;
    [ObservableProperty] private DateTime? _postponeDate;
    [ObservableProperty] private DateTime? _postponeTime;
    [ObservableProperty] private string _postponeError = "";

    [ObservableProperty] private bool _isCompleteOpen;
    [ObservableProperty] private FollowUpDocumentOption? _selectedDocument;
    [ObservableProperty] private string _completeReference = "";
    [ObservableProperty] private string _completeError = "";
    [ObservableProperty] private bool _isFollowUpDialogOpen;

    private CustomerFollowUpListItem? _dialogItem;

    partial void OnIsPostponeOpenChanged(bool value) =>
        IsFollowUpDialogOpen = value || IsCompleteOpen;

    partial void OnIsCompleteOpenChanged(bool value) =>
        IsFollowUpDialogOpen = IsPostponeOpen || value;

    partial void OnIsFollowUpDialogOpenChanged(bool value)
    {
        if (value)
            return;
        if (IsPostponeOpen)
            IsPostponeOpen = false;
        if (IsCompleteOpen)
            IsCompleteOpen = false;
    }

    public CustomerFollowUpsViewModel(
        ICustomerFollowUpService followUps,
        IAuthService auth,
        IUnitOfWork unitOfWork,
        ICurrentUserService currentUser,
        IServiceProvider services)
    {
        _followUps = followUps;
        _auth = auth;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _services = services;
        PageTitle = "متابعات الزبائن";
        BuildOptions();
    }

    public override bool CanRefresh => true;

    public override async Task InitializeAsync()
    {
        LoadPermissions(_currentUser, ScreenPermissionRegistry.CustomerFollowUps);
        await LoadLookupsAsync();
        ConsumePendingNavigation();
        await ReloadAsync();
    }

    public override Task RefreshAsync() => ReloadAsync();

    public async Task ApplyExternalNavigationAsync()
    {
        if (!CustomerFollowUpNavigation.HasPending)
            return;

        ConsumePendingNavigation();
        await ReloadAsync();
    }

    [RelayCommand]
    private async Task ReloadAsync()
    {
        if (IsBusy)
            return;

        IsBusy = true;
        try
        {
            var summary = await _followUps.GetSummaryAsync();

            DueTodayText = summary.DueToday.ToString("N0");
            OverdueText = summary.Overdue.ToString("N0");
            UpcomingText = summary.Upcoming.ToString("N0");
            CompletedText = summary.Completed.ToString("N0");
            WithoutReminderText = summary.WithoutReminder > 0
                ? $"{summary.WithoutReminder:N0} ملاحظة مفتوحة بدون موعد"
                : "";

            var items = await _followUps.SearchAsync(BuildQuery());
            Rows.Clear();
            foreach (var item in items)
            {
                item.IsHighlighted = item.Id == _highlightId;
                Rows.Add(item);
            }

            _highlightId = null;
            HasRows = Rows.Count > 0;
            LimitHint = Rows.Count >= 300
                ? "يتم عرض أحدث 300 متابعة. ضيّق التصفية لرؤية الباقي."
                : "";
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ApplyBucketAsync(string? bucketName)
    {
        var bucket = bucketName switch
        {
            "Overdue" => CustomerFollowUpBucket.Overdue,
            "DueToday" => CustomerFollowUpBucket.DueToday,
            "Upcoming" => CustomerFollowUpBucket.Upcoming,
            "Completed" => CustomerFollowUpBucket.Completed,
            _ => (CustomerFollowUpBucket?)null
        };

        if (bucket is not null && SelectedBucket?.Value == bucket)
            SelectedBucket = BucketOptions[0];
        else
            SelectedBucket = BucketOptions.First(o => o.Value == bucket);

        await ReloadAsync();
    }

    [RelayCommand]
    private void BeginCreate()
    {
        if (!CanAdd)
        {
            BeautifulMessageDialog.ShowWarning("ليست لديك صلاحية إضافة متابعة.");
            return;
        }

        BeginCreate(SelectedFilterCustomer);
    }

    [RelayCommand]
    private void BeginEdit(CustomerFollowUpListItem? item)
    {
        if (item is null)
            return;
        if (!CanEdit)
        {
            BeautifulMessageDialog.ShowWarning("ليست لديك صلاحية تعديل المتابعة.");
            return;
        }

        if (!item.CanAct)
        {
            BeautifulMessageDialog.ShowWarning("لا يمكن تعديل متابعة مكتملة أو ملغاة. أضف ملاحظة جديدة.");
            return;
        }

        _editingId = item.Id;
        EditorTitle = "تعديل المتابعة";
        EditorError = "";
        SelectedKind = KindOptions.FirstOrDefault(k => k.Value == item.Kind) ?? KindOptions[0];
        SelectedPriority = PriorityOptions.FirstOrDefault(p => p.Value == item.Priority) ?? PriorityOptions[1];
        EditBody = item.Body;
        EditAmount = item.DueAmount is > 0 ? item.DueAmount.Value.ToString("0.##", CultureInfo.CurrentCulture) : "";
        EditReminderDate = item.ReminderAt?.Date;
        EditReminderTime = item.ReminderAt;
        SelectedEditorAssignee = EditorAssignees.FirstOrDefault(a => a.Id == item.AssignedUserId)
                                 ?? EditorAssignees.FirstOrDefault();
        var customer = _allCustomers.FirstOrDefault(c => c.Id == item.CustomerId);
        SelectedEditorCustomer = customer;
        EditorCustomerSearch = customer?.Name ?? item.CustomerName;
        IsEditorOpen = true;
    }

    [RelayCommand]
    private void CloseEditor()
    {
        IsEditorOpen = false;
        EditorError = "";
        _editingId = null;
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (_editingId is null && !CanAdd)
            return;
        if (_editingId is not null && !CanEdit)
            return;

        try
        {
            var model = BuildWriteModel();
            if (_editingId is int id)
            {
                await _followUps.UpdateAsync(id, model);
                _highlightId = id;
                BeautifulMessageDialog.ShowSuccess("تم تحديث المتابعة.");
            }
            else
            {
                _highlightId = await _followUps.CreateAsync(model);
                BeautifulMessageDialog.ShowSuccess("تمت إضافة الملاحظة.");
            }

            CloseEditor();
            await ReloadAsync();
        }
        catch (Exception ex)
        {
            EditorError = ex.Message;
        }
    }

    [RelayCommand]
    private void BeginPostpone(CustomerFollowUpListItem? item)
    {
        if (!EnsureCanEdit(item))
            return;

        _dialogItem = item;
        var suggestion = DateTime.Now.AddHours(1);
        PostponeDate = suggestion.Date;
        PostponeTime = suggestion;
        PostponeError = "";
        IsPostponeOpen = true;
    }

    [RelayCommand]
    private void ApplyPostponePreset(string? preset)
    {
        var now = DateTime.Now;
        var next = preset switch
        {
            "tomorrow" => now.Date.AddDays(1).AddHours(9),
            "3days" => now.Date.AddDays(3).AddHours(9),
            _ => now.AddHours(1)
        };
        PostponeDate = next.Date;
        PostponeTime = next;
        PostponeError = "";
    }

    [RelayCommand]
    private void ClosePostpone() => IsPostponeOpen = false;

    [RelayCommand]
    private async Task ConfirmPostponeAsync()
    {
        if (_dialogItem is null || !CanEdit)
            return;

        try
        {
            if (PostponeDate is null)
                throw new InvalidOperationException("حدد تاريخ التأجيل.");

            var time = PostponeTime ?? PostponeDate.Value.Date.AddHours(9);
            var reminder = PostponeDate.Value.Date.AddHours(time.Hour).AddMinutes(time.Minute);
            await _followUps.PostponeAsync(_dialogItem.Id, reminder);
            _highlightId = _dialogItem.Id;
            IsPostponeOpen = false;
            BeautifulMessageDialog.ShowSuccess("تم تأجيل المتابعة.");
            await ReloadAsync();
        }
        catch (Exception ex)
        {
            PostponeError = ex.Message;
        }
    }

    [RelayCommand]
    private void BeginComplete(CustomerFollowUpListItem? item)
    {
        if (!EnsureCanEdit(item))
            return;

        _dialogItem = item;
        SelectedDocument = DocumentOptions[0];
        CompleteReference = "";
        CompleteError = "";
        IsCompleteOpen = true;
    }

    [RelayCommand]
    private void CloseComplete() => IsCompleteOpen = false;

    [RelayCommand]
    private async Task ConfirmCompleteAsync()
    {
        if (_dialogItem is null || !CanEdit)
            return;

        try
        {
            var kind = SelectedDocument?.Value ?? CustomerFollowUpDocumentKind.None;
            await _followUps.CompleteAsync(_dialogItem.Id, kind, CompleteReference);
            _highlightId = _dialogItem.Id;
            IsCompleteOpen = false;
            BeautifulMessageDialog.ShowSuccess("تم إكمال المتابعة دون أي حركة مالية.");
            await ReloadAsync();
        }
        catch (Exception ex)
        {
            CompleteError = ex.Message;
        }
    }

    [RelayCommand]
    private async Task CancelFollowUpAsync(CustomerFollowUpListItem? item)
    {
        if (!EnsureCanEdit(item) || item is null)
            return;

        if (!BeautifulMessageDialog.ShowConfirm("إلغاء هذه المتابعة وإبقاؤها في السجل؟", "إلغاء المتابعة"))
            return;

        try
        {
            await _followUps.CancelAsync(item.Id);
            await ReloadAsync();
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
    }

    [RelayCommand]
    private async Task DeleteAsync(CustomerFollowUpListItem? item)
    {
        if (item is null)
            return;
        if (!CanDelete)
        {
            BeautifulMessageDialog.ShowWarning("ليست لديك صلاحية الحذف.");
            return;
        }

        if (!BeautifulMessageDialog.ShowConfirm("حذف هذه الملاحظة من السجل؟", "حذف المتابعة"))
            return;

        try
        {
            await _followUps.DeleteAsync(item.Id);
            await ReloadAsync();
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
    }

    [RelayCommand]
    private async Task ConvertToTaskAsync(CustomerFollowUpListItem? item)
    {
        if (item is null)
            return;
        if (!CanAdd)
        {
            BeautifulMessageDialog.ShowWarning("ليست لديك صلاحية إنشاء مهمة.");
            return;
        }

        if (item.HasLinkedTask)
        {
            BeautifulMessageDialog.ShowInfo($"هذه المتابعة مرتبطة بالمهمة رقم {item.LinkedUserTaskId}.");
            return;
        }

        if (!BeautifulMessageDialog.ShowConfirm(
                "تحويل هذه المتابعة إلى مهمة في قائمة المهام الحالية؟",
                "تحويل إلى مهمة"))
            return;

        try
        {
            var taskId = await _followUps.ConvertToTaskAsync(item.Id);
            _highlightId = item.Id;
            BeautifulMessageDialog.ShowSuccess($"تم إنشاء المهمة رقم {taskId} وإسنادها للموظف المسؤول.");
            await ReloadAsync();
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
    }

    [RelayCommand]
    private async Task OpenStatementAsync(CustomerFollowUpListItem? item)
    {
        if (item is null)
            return;
        if (_services.GetService(typeof(MainWindowViewModel)) is not MainWindowViewModel main)
            return;

        CustomerStatementNavigation.PendingCustomerId = item.CustomerId;
        await main.OpenTabAsync(
            typeof(CustomerStatementViewModel),
            "كشف حساب عميل",
            PackIconKind.AccountCash,
            activateIfExists: false);

        if (main.CurrentViewModel is not CustomerStatementViewModel)
            CustomerStatementNavigation.PendingCustomerId = null;
    }

    partial void OnFilterCustomerSearchChanged(string value)
    {
        if (SelectedFilterCustomer is not null && SelectedFilterCustomer.Name == value)
            return;

        SelectedFilterCustomer = null;
        CustomerComboBoxFilter.Apply(_allCustomers, FilteredCustomers, value);
    }

    partial void OnSelectedFilterCustomerChanged(Customer? value)
    {
        if (value is not null)
            FilterCustomerSearch = value.Name;
    }

    partial void OnEditorCustomerSearchChanged(string value)
    {
        if (SelectedEditorCustomer is not null && SelectedEditorCustomer.Name == value)
            return;

        SelectedEditorCustomer = null;
        CustomerComboBoxFilter.Apply(_allCustomers, EditorCustomers, value);
    }

    partial void OnSelectedEditorCustomerChanged(Customer? value)
    {
        if (value is not null)
            EditorCustomerSearch = value.Name;
    }

    private void ConsumePendingNavigation()
    {
        if (!CustomerFollowUpNavigation.HasPending)
            return;

        var (customerId, openComposer) = CustomerFollowUpNavigation.Take();
        Customer? customer = null;
        if (customerId is int id)
        {
            customer = _allCustomers.FirstOrDefault(c => c.Id == id);
            if (customer is not null)
            {
                SelectedFilterCustomer = customer;
                FilterCustomerSearch = customer.Name;
            }
        }

        if (openComposer && customer is not null && CanAdd)
            BeginCreate(customer);
    }

    private void BeginCreate(Customer? customer)
    {
        _editingId = null;
        EditorTitle = "ملاحظة سريعة";
        EditorError = "";
        SelectedKind = KindOptions.FirstOrDefault(k => k.Value == CustomerFollowUpKind.Call) ?? KindOptions[0];
        SelectedPriority = PriorityOptions.FirstOrDefault(p => p.Value == CustomerFollowUpPriority.Normal) ?? PriorityOptions[0];
        EditBody = "";
        EditAmount = "";
        EditReminderDate = null;
        EditReminderTime = null;
        SelectedEditorAssignee = EditorAssignees.FirstOrDefault(a => a.Id == _currentUser.UserId)
                                 ?? EditorAssignees.FirstOrDefault();
        SelectedEditorCustomer = customer;
        EditorCustomerSearch = customer?.Name ?? "";
        IsEditorOpen = true;
    }

    private async Task LoadLookupsAsync()
    {
        _allCustomers.Clear();
        foreach (var customer in (await _unitOfWork.Customers.GetAllAsync()).OrderBy(c => c.Name))
            _allCustomers.Add(customer);
        CustomerComboBoxFilter.Apply(_allCustomers, FilteredCustomers, FilterCustomerSearch);
        CustomerComboBoxFilter.Apply(_allCustomers, EditorCustomers, EditorCustomerSearch);

        var users = (await _auth.GetAllUsersAsync())
            .Where(u => u.IsActive)
            .OrderBy(u => u.FullName)
            .Select(u => new TaskAssigneeItem
            {
                Id = u.Id,
                DisplayName = string.IsNullOrWhiteSpace(u.FullName) ? u.Username : u.FullName
            })
            .ToList();

        AssigneeFilters.Clear();
        AssigneeFilters.Add(new TaskAssigneeItem { Id = 0, DisplayName = "كل الموظفين" });
        EditorAssignees.Clear();
        foreach (var user in users)
        {
            AssigneeFilters.Add(user);
            EditorAssignees.Add(user);
        }

        SelectedAssigneeFilter ??= AssigneeFilters[0];
    }

    private CustomerFollowUpQuery BuildQuery() => new()
    {
        CustomerId = SelectedFilterCustomer?.Id,
        CustomerSearch = SelectedFilterCustomer is null ? FilterCustomerSearch : null,
        AssignedUserId = SelectedAssigneeFilter is { Id: > 0 } assignee ? assignee.Id : null,
        Status = SelectedStatus?.Value,
        Kind = SelectedKindFilter?.Value,
        Bucket = SelectedBucket?.Value,
        From = FilterFrom,
        To = FilterTo
    };

    private CustomerFollowUpWriteModel BuildWriteModel()
    {
        if (SelectedEditorCustomer is null)
            throw new InvalidOperationException("اختر الزبون.");
        if (SelectedEditorAssignee is null)
            throw new InvalidOperationException("اختر الموظف المسؤول.");

        decimal? amount = null;
        if (!string.IsNullOrWhiteSpace(EditAmount))
        {
            if (!decimal.TryParse(EditAmount.Trim(), NumberStyles.Number, CultureInfo.CurrentCulture, out var parsed)
                && !decimal.TryParse(EditAmount.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out parsed))
                throw new InvalidOperationException("المبلغ غير صالح.");
            if (parsed < 0)
                throw new InvalidOperationException("المبلغ لا يمكن أن يكون سالباً.");
            amount = parsed;
        }

        return new CustomerFollowUpWriteModel
        {
            CustomerId = SelectedEditorCustomer.Id,
            Kind = SelectedKind?.Value ?? CustomerFollowUpKind.GeneralNote,
            Priority = SelectedPriority?.Value ?? CustomerFollowUpPriority.Normal,
            Body = EditBody,
            ReminderAt = BuildReminder(),
            AssignedUserId = SelectedEditorAssignee.Id,
            DueAmount = amount
        };
    }

    private DateTime? BuildReminder()
    {
        if (EditReminderDate is null && EditReminderTime is null)
            return null;
        if (EditReminderDate is null)
            throw new InvalidOperationException("حدد تاريخ التذكير مع الوقت.");

        var time = EditReminderTime ?? EditReminderDate.Value.Date.AddHours(9);
        return EditReminderDate.Value.Date.AddHours(time.Hour).AddMinutes(time.Minute);
    }

    private bool EnsureCanEdit(CustomerFollowUpListItem? item)
    {
        if (item is null)
            return false;
        if (!CanEdit)
        {
            BeautifulMessageDialog.ShowWarning("ليست لديك صلاحية تعديل المتابعة.");
            return false;
        }

        if (!item.CanAct)
        {
            BeautifulMessageDialog.ShowWarning("هذه المتابعة لم تعد مفتوحة.");
            return false;
        }

        return true;
    }

    private void BuildOptions()
    {
        BucketOptions.Add(new FollowUpBucketOption(null, "كل المواعيد"));
        BucketOptions.Add(new FollowUpBucketOption(CustomerFollowUpBucket.DueToday, "مستحقة اليوم"));
        BucketOptions.Add(new FollowUpBucketOption(CustomerFollowUpBucket.Overdue, "متأخرة"));
        BucketOptions.Add(new FollowUpBucketOption(CustomerFollowUpBucket.Upcoming, "قادمة"));
        BucketOptions.Add(new FollowUpBucketOption(CustomerFollowUpBucket.Completed, "مكتملة"));
        BucketOptions.Add(new FollowUpBucketOption(CustomerFollowUpBucket.NoReminder, "بدون موعد"));
        SelectedBucket = BucketOptions[0];

        StatusOptions.Add(new FollowUpStatusOption(null, "كل الحالات"));
        StatusOptions.Add(new FollowUpStatusOption(CustomerFollowUpStatus.Open, "مفتوحة"));
        StatusOptions.Add(new FollowUpStatusOption(CustomerFollowUpStatus.Postponed, "مؤجلة"));
        StatusOptions.Add(new FollowUpStatusOption(CustomerFollowUpStatus.Completed, "مكتملة"));
        StatusOptions.Add(new FollowUpStatusOption(CustomerFollowUpStatus.Cancelled, "ملغاة"));
        SelectedStatus = StatusOptions[0];

        KindFilters.Add(new FollowUpKindOption(null, "كل الأنواع"));
        foreach (var kind in Enum.GetValues<CustomerFollowUpKind>())
        {
            var option = new FollowUpKindOption(kind, CustomerFollowUpText.Kind(kind));
            KindFilters.Add(option);
            KindOptions.Add(new FollowUpKindOption(kind, option.Label));
        }

        SelectedKindFilter = KindFilters[0];
        SelectedKind = KindOptions.FirstOrDefault();

        foreach (var priority in Enum.GetValues<CustomerFollowUpPriority>())
            PriorityOptions.Add(new FollowUpPriorityOption(priority, CustomerFollowUpText.Priority(priority)));
        SelectedPriority = PriorityOptions.FirstOrDefault(p => p.Value == CustomerFollowUpPriority.Normal);

        DocumentOptions.Add(new FollowUpDocumentOption(CustomerFollowUpDocumentKind.None, "بدون ربط مستند"));
        DocumentOptions.Add(new FollowUpDocumentOption(CustomerFollowUpDocumentKind.ReceiptVoucher, "سند قبض"));
        DocumentOptions.Add(new FollowUpDocumentOption(CustomerFollowUpDocumentKind.SalesInvoice, "فاتورة"));
        SelectedDocument = DocumentOptions[0];
    }
}

public sealed record FollowUpBucketOption(CustomerFollowUpBucket? Value, string Label);
public sealed record FollowUpStatusOption(CustomerFollowUpStatus? Value, string Label);
public sealed record FollowUpKindOption(CustomerFollowUpKind? Value, string Label);
public sealed record FollowUpPriorityOption(CustomerFollowUpPriority Value, string Label);
public sealed record FollowUpDocumentOption(CustomerFollowUpDocumentKind Value, string Label);
