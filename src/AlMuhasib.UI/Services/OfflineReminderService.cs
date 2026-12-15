using System.IO;
using System.Text.Json;
using System.Windows.Threading;
using AlMuhasib.Core;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using Microsoft.Extensions.DependencyInjection;

namespace AlMuhasib.UI.Services;

public sealed class OfflineReminderService : IOfflineReminderService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IUserPreferencesService _preferences;
    private readonly ISystemProfileService _systemProfile;
    private readonly ISharedFeatureSettingsService _sharedFeatures;
    private readonly ICurrentUserService _currentUser;
    private readonly DispatcherTimer _timer;
    private readonly string _statePath;
    private HashSet<string> _notifiedToday = new(StringComparer.Ordinal);

    public event Action<OfflineReminderEvent>? ReminderRaised;

    public OfflineReminderService(
        IServiceScopeFactory scopeFactory,
        IUserPreferencesService preferences,
        ISystemProfileService systemProfile,
        ISharedFeatureSettingsService sharedFeatures,
        ICurrentUserService currentUser)
    {
        _scopeFactory = scopeFactory;
        _preferences = preferences;
        _systemProfile = systemProfile;
        _sharedFeatures = sharedFeatures;
        _currentUser = currentUser;
        _statePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AlMuhasib",
            "reminder-state.json");
        LoadState();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        _timer.Tick += async (_, _) => await CheckRemindersAsync();
    }

    public void Start()
    {
        if (_systemProfile.ActiveSystem == ApplicationSystemType.Accounting
            || (_preferences.Current.FeatureFlags.Installments && ResolveInstallmentRemindersEnabled())
            || _preferences.Current.Reminders.RealEstateDebtRemindersEnabled)
            _timer.Start();
    }

    public void Stop() => _timer.Stop();

    private async Task CheckRemindersAsync()
    {
        try
        {
            var today = DateTime.Today;
            if (_lastStateDate != today)
            {
                _notifiedToday.Clear();
                _lastStateDate = today;
                SaveState();
            }

            await using var scope = _scopeFactory.CreateAsyncScope();

            if (_systemProfile.ActiveSystem == ApplicationSystemType.RealEstateContracts
                && _preferences.Current.Reminders.RealEstateDebtRemindersEnabled)
            {
                await CheckRealEstateDebtsAsync(scope.ServiceProvider, today);
            }
            else if (_preferences.Current.FeatureFlags.Installments
                     && ResolveInstallmentRemindersEnabled())
            {
                await CheckInstallmentsAsync(scope.ServiceProvider, today);
            }

            if (_systemProfile.ActiveSystem == ApplicationSystemType.Accounting)
                await CheckCustomerFollowUpsAsync(scope.ServiceProvider, DateTime.Now);

            SaveState();
        }
        catch
        {
            // silent — offline reminders should not crash the app
        }
    }

    private async Task CheckCustomerFollowUpsAsync(IServiceProvider sp, DateTime now)
    {
        if (!_currentUser.IsAdmin && !_currentUser.CanView(ScreenPermissionRegistry.CustomerFollowUps))
            return;

        var followUps = sp.GetService<ICustomerFollowUpService>();
        if (followUps is null)
            return;

        var due = await followUps.GetDueRemindersAsync(now);
        var visible = due.Where(item =>
            _currentUser.IsAdmin
            || _currentUser.UserId == item.AssignedUserId
            || _currentUser.UserId == item.CreatedByUserId).ToList();

        var overdue = new List<string>();
        var dueNow = new List<string>();
        foreach (var item in visible)
        {
            if (item.IsOverdueDay)
            {
                var key = $"cf-overdue-{item.Id}-{now:yyyyMMdd}";
                if (!_notifiedToday.Add(key))
                    continue;
                overdue.Add(FormatFollowUp(item));
            }
            else
            {
                var key = $"cf-due-{item.Id}-{item.ReminderAt:yyyyMMddHHmm}";
                if (!_notifiedToday.Add(key))
                    continue;
                dueNow.Add(FormatFollowUp(item));
            }
        }

        RaiseFollowUpBatch(overdue, "متابعة متأخرة", "متابعات متأخرة", isOverdue: true);
        RaiseFollowUpBatch(dueNow, "موعد متابعة", "مواعيد متابعة", isOverdue: false);
    }

    private void RaiseFollowUpBatch(List<string> lines, string oneTitle, string manyTitle, bool isOverdue)
    {
        if (lines.Count == 0)
            return;

        var preview = string.Join(" · ", lines.Take(3));
        ReminderRaised?.Invoke(new OfflineReminderEvent
        {
            Id = $"cf-batch-{(isOverdue ? "overdue" : "due")}-{DateTime.Now:yyyyMMddHHmmss}",
            Title = lines.Count == 1 ? oneTitle : $"{manyTitle} ({lines.Count})",
            Message = preview,
            IsOverdue = isOverdue
        });
    }

    private static string FormatFollowUp(Core.Models.CustomerFollowUpReminder item)
    {
        var kind = CustomerFollowUpText.Kind(item.Kind);
        var body = item.Body.Length > 60 ? item.Body[..60] + "…" : item.Body;
        return $"{item.CustomerName} — {kind}: {body}";
    }

    private async Task CheckInstallmentsAsync(IServiceProvider sp, DateTime today)
    {
        var installmentService = sp.GetService<IInstallmentService>();
        if (installmentService is null)
            return;

        await installmentService.UpdateOverdueStatusesAsync();

        var overdue = await installmentService.GetOverdueInstallmentsAsync();
        foreach (var inst in overdue)
        {
            var key = $"overdue-{inst.Id}-{today:yyyyMMdd}";
            if (_notifiedToday.Contains(key)) continue;
            _notifiedToday.Add(key);
            ReminderRaised?.Invoke(new OfflineReminderEvent
            {
                Id = key,
                Title = "قسط متأخر",
                Message = $"قسط متأخر بمبلغ {inst.RemainingAmount:N0} د.ع — استحقاق {inst.DueDate:yyyy/MM/dd}",
                IsOverdue = true
            });
        }

        var dueToday = (await installmentService.GetPagedInstallmentsAsync(1, 500))
            .Items.Where(i => i.DueDate.Date == today && i.RemainingAmount > 0
                              && i.Status != InstallmentStatus.Paid);
        foreach (var inst in dueToday)
        {
            var key = $"today-{inst.Id}-{today:yyyyMMdd}";
            if (_notifiedToday.Contains(key)) continue;
            _notifiedToday.Add(key);
            ReminderRaised?.Invoke(new OfflineReminderEvent
            {
                Id = key,
                Title = "قسط مستحق اليوم",
                Message = $"قسط مستحق اليوم بمبلغ {inst.RemainingAmount:N0} د.ع",
                IsOverdue = false
            });
        }
    }

    private async Task CheckRealEstateDebtsAsync(IServiceProvider sp, DateTime today)
    {
        var contractService = sp.GetService<IRealEstateContractService>();
        if (contractService is null)
            return;

        var debts = await contractService.GetDebtsAsync(overdueOnly: false);
        foreach (var debt in debts)
        {
            if (debt.IsOverdue)
            {
                var key = $"re-overdue-{debt.ContractId}-{today:yyyyMMdd}";
                if (_notifiedToday.Contains(key)) continue;
                _notifiedToday.Add(key);
                ReminderRaised?.Invoke(new OfflineReminderEvent
                {
                    Id = key,
                    Title = "دين عقاري متأخر",
                    Message = $"{debt.DebtorName} — متبقي {debt.RemainingAmount:N0} — عقد {debt.ContractNumber}",
                    IsOverdue = true
                });
            }
            else if (debt.DueDate?.Date == today)
            {
                var key = $"re-today-{debt.ContractId}-{today:yyyyMMdd}";
                if (_notifiedToday.Contains(key)) continue;
                _notifiedToday.Add(key);
                ReminderRaised?.Invoke(new OfflineReminderEvent
                {
                    Id = key,
                    Title = "دين عقاري مستحق اليوم",
                    Message = $"{debt.DebtorName} — متبقي {debt.RemainingAmount:N0} — عقد {debt.ContractNumber}",
                    IsOverdue = false
                });
            }
        }
    }

    private DateTime _lastStateDate = DateTime.Today;

    private void LoadState()
    {
        if (!File.Exists(_statePath)) return;
        try
        {
            var json = File.ReadAllText(_statePath);
            var state = JsonSerializer.Deserialize<ReminderState>(json);
            if (state is null) return;
            _lastStateDate = state.Date;
            if (state.Date == DateTime.Today)
                _notifiedToday = state.Keys.ToHashSet(StringComparer.Ordinal);
        }
        catch { /* ignore */ }
    }

    private void SaveState()
    {
        try
        {
            var state = new ReminderState { Date = DateTime.Today, Keys = _notifiedToday.ToList() };
            var dir = Path.GetDirectoryName(_statePath)!;
            Directory.CreateDirectory(dir);
            File.WriteAllText(_statePath, JsonSerializer.Serialize(state, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* ignore */ }
    }

    private bool ResolveInstallmentRemindersEnabled() =>
        _sharedFeatures.IsReady
            ? _sharedFeatures.Current.InstallmentRemindersEnabled
            : _preferences.Current.Reminders.InstallmentRemindersEnabled;

    private sealed class ReminderState
    {
        public DateTime Date { get; set; }
        public List<string> Keys { get; set; } = [];
    }
}
