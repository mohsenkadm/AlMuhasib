using System.Diagnostics;
using System.Globalization;
using System.Windows;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Core.Models.MonthlyBusinessStory;
using AlMuhasib.UI.ViewModels;
using AlMuhasib.UI.Windows;
using Microsoft.Extensions.DependencyInjection;

namespace AlMuhasib.UI.Services;

public sealed class MonthlyBusinessStoryLauncher : IMonthlyBusinessStoryLauncher
{
    private readonly IServiceProvider _services;
    private readonly IFeatureFlagService _featureFlags;
    private readonly ICurrentUserService _currentUser;
    private readonly ISharedFeatureSettingsService _sharedSettings;
    private readonly IUserPreferencesService _preferences;
    private readonly IToastNotificationService _toast;

    private MonthlyBusinessStoryWindow? _window;
    private MonthlyBusinessStoryViewModel? _viewModel;

    public MonthlyBusinessStoryLauncher(
        IServiceProvider services,
        IFeatureFlagService featureFlags,
        ICurrentUserService currentUser,
        ISharedFeatureSettingsService sharedSettings,
        IUserPreferencesService preferences,
        IToastNotificationService toast)
    {
        _services = services;
        _featureFlags = featureFlags;
        _currentUser = currentUser;
        _sharedSettings = sharedSettings;
        _preferences = preferences;
        _toast = toast;
    }

    public bool IsOpen => _window is not null;

    public async Task OpenAsync(
        DateTime? anchorDate = null,
        StoryPeriodKind? periodKind = null,
        StorySlideKind? startSlide = null)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null)
            return;

        if (!dispatcher.CheckAccess())
        {
            await dispatcher.InvokeAsync(() => OpenAsync(anchorDate, periodKind, startSlide)).Task.Unwrap();
            return;
        }

        if (!_featureFlags.MonthlyBusinessStory)
        {
            _toast.ShowWarning("فعّل ميزة «قصة الشهر» من إعدادات الميزات");
            return;
        }

        if (!HasAccess())
        {
            _toast.ShowWarning($"ليس لديك صلاحية للوصول إلى: {ScreenPermissionRegistry.GetLabel(ScreenPermissionRegistry.MonthlyBusinessStory)}");
            return;
        }

        // إعادة الفتح تغلق النسخة الحالية أولاً.
        Close();

        MonthlyBusinessStoryViewModel viewModel;
        MonthlyBusinessStoryWindow window;
        try
        {
            viewModel = _services.GetRequiredService<MonthlyBusinessStoryViewModel>();
            window = _services.GetRequiredService<MonthlyBusinessStoryWindow>();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[MonthlyStory] create failed: {ex}");
            _toast.ShowError("تعذّر فتح قصة الشهر");
            return;
        }

        _viewModel = viewModel;
        _window = window;
        viewModel.SlideSeen += OnSlideSeen;
        window.Initialize(viewModel);
        window.Closed += OnWindowClosed;

        window.WindowState = WindowState.Maximized;
        window.Show();
        window.Activate();

        // بعد إظهار النافذة: تحميل كامل ثم تطبيق كل الشرائح على الواجهة.
        try
        {
            await viewModel.StartAsync(anchorDate, periodKind, startSlide);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[MonthlyStory] load task failed: {ex}");
            _toast.ShowError("تعذّر تحميل كل شرائح القصة");
        }
    }

    public async Task<bool> TryAutoShowAfterLoginAsync()
    {
        try
        {
            var options = _sharedSettings.Current?.Story;
            if (options is null || !options.AutoShowOnMonthStart || !_featureFlags.MonthlyBusinessStory)
                return false;

            if (!HasAccess())
                return false;

            var today = DateTime.Today;
            if (today.Day != 1)
                return false;

            var key = today.ToString("yyyy-MM", CultureInfo.InvariantCulture);
            if (string.Equals(_preferences.Current.LastAutoMonthlyStoryKey, key, StringComparison.Ordinal))
                return false;

            var previousMonth = new DateTime(today.Year, today.Month, 1).AddMonths(-1);
            await OpenAsync(previousMonth, StoryPeriodKind.Month);

            if (IsOpen)
                _preferences.Update(p => p.LastAutoMonthlyStoryKey = key);

            return IsOpen;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[MonthlyStory] auto-show failed: {ex}");
            return false;
        }
    }

    public void Close()
    {
        if (_window is null)
            return;

        var window = _window;
        _window = null;
        window.Closed -= OnWindowClosed;
        try
        {
            window.Close();
        }
        catch (InvalidOperationException)
        {
            // النافذة قيد الإغلاق أصلاً.
        }

        FinishClose();
    }

    private bool HasAccess() =>
        _currentUser.IsAdmin
        || _currentUser.CanView(ScreenPermissionRegistry.MonthlyBusinessStory);

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        if (sender is Window w)
            w.Closed -= OnWindowClosed;

        _window = null;
        FinishClose();
    }

    private void FinishClose()
    {
        if (_viewModel is not null)
            _viewModel.SlideSeen -= OnSlideSeen;

        // Dispose تُستدعى من Closed للنافذة؛ نُفرّغ المرجع فقط لتجنّب الازدواجية.
        _viewModel = null;
        RefreshDashboardStoryRings();
    }

    private void OnSlideSeen(object? sender, StorySlideKind e) => RefreshDashboardStoryRings();

    private void RefreshDashboardStoryRings()
    {
        try
        {
            var main = _services.GetService<MainWindowViewModel>();
            var dashboard = main?.OpenTabs
                .Select(t => t.ViewModel)
                .OfType<DashboardViewModel>()
                .FirstOrDefault()
                ?? main?.SelectedTab?.ViewModel as DashboardViewModel;

            dashboard?.RefreshStoryRingSeenState();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[MonthlyStory] ring refresh skipped: {ex.Message}");
        }
    }
}
