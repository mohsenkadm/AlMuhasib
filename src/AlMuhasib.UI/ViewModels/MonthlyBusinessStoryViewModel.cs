using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using AlMuhasib.Core;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Core.Models.MonthlyBusinessStory;
using AlMuhasib.Core.Models.Ux;
using AlMuhasib.Infrastructure.Data;
using AlMuhasib.UI.Helpers;
using AlMuhasib.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;

namespace AlMuhasib.UI.ViewModels;

/// <summary>جزء شريط التقدّم لشريحة واحدة.</summary>
public sealed partial class StoryProgressItem : ObservableObject
{
    [ObservableProperty]
    private double _fraction;
}

/// <summary>
/// قصة النشاط بملء الشاشة. هيكل الشرائح الكامل يظهر فوراً أثناء التحميل،
/// والتنقل بين الشرائح لا يعيد التحميل أبداً.
/// </summary>
public sealed partial class MonthlyBusinessStoryViewModel : ViewModelBase, IDisposable
{
    private readonly IMonthlyBusinessStoryService _storyService;
    private readonly ICurrentUserService _currentUser;
    private readonly ISharedFeatureSettingsService _sharedSettings;
    private readonly IUserPreferencesService _preferences;
    private readonly MonthlyBusinessStoryExportService _export;
    private readonly IToastNotificationService _toast;
    private readonly IDbContextFactory<AppDbContext> _dbFactory;

    private readonly CancellationTokenSource _lifetimeCts = new();
    private CancellationTokenSource? _loadCts;
    private int _loadVersion;
    private bool _holdPaused;
    private bool _userPaused;
    private bool _disposed;
    private DateTime? _anchorDate;
    private StorySlideKind? _pendingStartSlide;
    private MonthlyBusinessStoryResult? _lastResult;
    private DateTime _seenPeriodFrom = DateTime.Today;

    public MonthlyBusinessStoryViewModel(
        IMonthlyBusinessStoryService storyService,
        ICurrentUserService currentUser,
        ISharedFeatureSettingsService sharedSettings,
        IUserPreferencesService preferences,
        MonthlyBusinessStoryExportService export,
        IToastNotificationService toast,
        IDbContextFactory<AppDbContext> dbFactory)
    {
        _storyService = storyService;
        _currentUser = currentUser;
        _sharedSettings = sharedSettings;
        _preferences = preferences;
        _export = export;
        _toast = toast;
        _dbFactory = dbFactory;

        PageTitle = "قصة الشهر";
        ApplyOptions();
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CanExport))
                NotifyExportCommands();
        };
    }

    // ───────────── Observable state ─────────────

    [ObservableProperty]
    private ObservableCollection<StorySlide> _slides = [];

    [ObservableProperty]
    private ObservableCollection<StoryProgressItem> _progressItems = [];

    /// <summary>يُرفع بعد استبدال قائمة الشرائح بالكامل — النافذة تصفّر الحركة دون كسر Binding.</summary>
    public event EventHandler? SlidesReloaded;

    /// <summary>أُعلّمت شريحة كمشاهَدة — الداشبورد يحدّث حدود الحلقات.</summary>
    public event EventHandler<StorySlideKind>? SlideSeen;

    [ObservableProperty]
    private StoryPeriodKind _periodKind = StoryPeriodKind.Month;

    [ObservableProperty]
    private int _currentSlideIndex;

    [ObservableProperty]
    private StorySlide? _currentSlide;

    [ObservableProperty]
    private double _currentFraction;

    [ObservableProperty]
    private bool _isPaused;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string _loadingSubtitle = string.Empty;

    [ObservableProperty]
    private byte[]? _loadingLogoBytes;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private string _companyName = string.Empty;

    [ObservableProperty]
    private string _titleArabic = string.Empty;

    [ObservableProperty]
    private bool _reduceMotion;

    [ObservableProperty]
    private int _slideDurationSeconds = 5;

    [ObservableProperty]
    private bool _autoPlay = true;

    [ObservableProperty]
    private bool _canReplay;

    [ObservableProperty]
    private bool _isExporting;

    [ObservableProperty]
    private bool _hasData;

    [ObservableProperty]
    private bool _canExport;

    /// <summary>هل تُشغَّل الحركات (تقليل الحركة + إعدادات ويندوز).</summary>
    public bool MotionEnabled => StoryMotionHelper.ShouldAnimate(ReduceMotion);

    public bool IsLastSlide => Slides.Count > 0 && CurrentSlideIndex >= Slides.Count - 1;

    public bool IsClosingSlide => CurrentSlide is ClosingSlide;

    public bool ShowClosingActions => IsClosingSlide && !IsExporting;

    public bool IsWeek => PeriodKind == StoryPeriodKind.Week;
    public bool IsMonth => PeriodKind == StoryPeriodKind.Month;
    public bool IsYear => PeriodKind == StoryPeriodKind.Year;

    /// <summary>يُضبط من النافذة: العنصر المرئي الذي يُصدَّر كصورة.</summary>
    public Func<FrameworkElement?>? SlideVisualProvider { get; set; }

    /// <summary>أُغلقت القصة من الأوامر — النافذة تستمع لإغلاق نفسها.</summary>
    public event EventHandler? CloseRequested;

    /// <summary>أُعيد ضبط التشغيل (إعادة، تبديل فترة، وصول بيانات) — النافذة تصفّر مؤقتها.</summary>
    public event EventHandler? PlaybackReset;

    // ───────────── Access ─────────────

    public bool CanOpen =>
        _currentUser.IsAdmin || _currentUser.CanView(ScreenPermissionRegistry.MonthlyBusinessStory);

    private bool IncludeProfitAccess =>
        _currentUser.IsAdmin || _currentUser.CanView(ScreenPermissionRegistry.Reports);

    private MonthlyBusinessStoryOptions Options =>
        _sharedSettings.Current?.Story ?? new MonthlyBusinessStoryOptions();

    private void ApplyOptions()
    {
        var options = Options;
        ReduceMotion = options.ReduceMotion;
        SlideDurationSeconds = options.SlideDurationSeconds;
        AutoPlay = options.AutoPlay;
        CanExport = options.AllowExport
                    && (_currentUser.IsAdmin
                        || _currentUser.CanExport(ScreenPermissionRegistry.MonthlyBusinessStory));
    }

    // ───────────── Loading ─────────────

    /// <summary>يعرض الافتتاحية محلياً فوراً (متزامن) ثم يحمّل البيانات.</summary>
    public async Task StartAsync(
        DateTime? anchorDate = null,
        StoryPeriodKind? kind = null,
        StorySlideKind? startSlide = null)
    {
        if (!CanOpen)
        {
            ErrorMessage = "ليس لديك صلاحية لعرض قصة الشهر.";
            return;
        }

        _anchorDate = anchorDate;
        _pendingStartSlide = startSlide;
        if (kind is { } k)
            PeriodKind = k;

        ApplyOptions();
        await LoadAsync();
    }

    public override Task InitializeAsync() => StartAsync();

    private async Task LoadAsync()
    {
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeCts.Token);
        var token = _loadCts.Token;
        var version = ++_loadVersion;

        await RunOnUiAsync(() =>
        {
            ErrorMessage = null;
            HasData = false;
            _lastResult = null;
            IsLoading = true;
            // شاشة التحميل فقط — لا تُعرض شرائح فارغة قبل وصول الإحصائيات.
            PrepareLoadingShell();
        });

        _ = WriteAuditAsync("فتح قصة النشاط", $"الفترة: {PeriodKind}", token);

        try
        {
            var query = new MonthlyBusinessStoryQuery
            {
                PeriodKind = PeriodKind,
                AnchorDate = _anchorDate,
                IncludeProfitAccess = IncludeProfitAccess
            };

            // الموجة السريعة تُظهر الشرائح فوراً؛ الموجة الثقيلة تُحدّث لاحقاً دون شاشة انتظار طويلة.
            var progress = new Progress<MonthlyBusinessStoryResult>(partial =>
            {
                if (token.IsCancellationRequested || version != _loadVersion || _disposed)
                    return;

                _ = RunOnUiAsync(() =>
                {
                    if (token.IsCancellationRequested || version != _loadVersion || _disposed)
                        return;
                    ApplyResult(partial, preservePendingStart: true);
                    IsLoading = false;
                });
            });

            var result = await _storyService
                .GetStoryAsync(query, token, progress)
                .ConfigureAwait(false);
            if (token.IsCancellationRequested || version != _loadVersion || _disposed)
                return;

            await RunOnUiAsync(() =>
            {
                if (token.IsCancellationRequested || version != _loadVersion || _disposed)
                    return;
                ApplyResult(result);
                IsLoading = false;
            });
        }
        catch (OperationCanceledException)
        {
            // أُغلقت النافذة أو بُدّلت الفترة — لا شيء للعرض.
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[MonthlyStory] load failed: {ex}");
            if (version == _loadVersion && !token.IsCancellationRequested && !_disposed)
            {
                await RunOnUiAsync(() =>
                {
                    ErrorMessage = "تعذّر تحميل قصة النشاط. تحقق من الاتصال وحاول مجدداً.";
                    IsLoading = false;
                });
            }
        }
        finally
        {
            if (version == _loadVersion && !_disposed)
                await RunOnUiAsync(() => IsLoading = false);
        }
    }

    private static Task RunOnUiAsync(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            action();
            return Task.CompletedTask;
        }

        return dispatcher.InvokeAsync(action, DispatcherPriority.Normal).Task;
    }

    private void PrepareLoadingShell()
    {
        var branding = PrintBrandingProvider.Current;
        var range = MonthlyBusinessStoryPeriodHelper.Resolve(PeriodKind, _anchorDate);
        _seenPeriodFrom = range.From;

        CompanyName = branding.CompanyName;
        TitleArabic = MonthlyBusinessStoryPeriodHelper.Title(PeriodKind, range);
        LoadingSubtitle = StoryFormat.DateRange(range.From, range.To);
        LoadingLogoBytes = branding.ThermalLogoData is { Length: > 0 }
            ? branding.ThermalLogoData
            : branding.HeaderImageData;

        // إفراغ الشرائح حتى يظهر البروغرس بدل أرقام صفرية.
        ReplaceSlides([], resetIndex: true, startIndex: 0, notifyReload: false);
    }

    private void ApplyResult(MonthlyBusinessStoryResult result, bool preservePendingStart = false)
    {
        _lastResult = result;
        _seenPeriodFrom = result.From == default
            ? MonthlyBusinessStoryPeriodHelper.Resolve(PeriodKind, _anchorDate).From
            : result.From;
        CompanyName = string.IsNullOrWhiteSpace(result.CompanyName)
            ? PrintBrandingProvider.Current.CompanyName
            : result.CompanyName;
        TitleArabic = result.TitleArabic;

        var slides = result.Slides.Count > 0
            ? result.Slides.ToList()
            : [CurrentSlide ?? new OpeningSlide()];

        // إذا وصلت شريحة واحدة فقط من المصدر، أضف ختاماً حتى يبقى التنقل ممكناً.
        if (slides.Count == 1)
        {
            slides.Add(new ClosingSlide
            {
                NetSales = 0,
                InvoiceCount = 0,
                CanViewProfit = IncludeProfitAccess
            });
        }

        var startIndex = 0;
        var preferredKind = _pendingStartSlide ?? CurrentSlide?.Kind;
        if (preferredKind is { } startKind)
        {
            var idx = slides.FindIndex(s => s.Kind == startKind);
            if (idx >= 0)
                startIndex = idx;
            if (!preservePendingStart)
                _pendingStartSlide = null;
        }

        // عند تحديث الموجة الثقيلة نُبقي نفس الشريحة الحالية إن أمكن.
        if (!preservePendingStart && HasData && CurrentSlide is { } current)
        {
            var idx = slides.FindIndex(s => s.Kind == current.Kind);
            if (idx >= 0)
                startIndex = idx;
        }

        ReplaceSlides(slides, resetIndex: true, startIndex: startIndex, notifyReload: true);
        HasData = slides.Count > 0;
        NotifyExportCommands();
        NextCommand.NotifyCanExecuteChanged();
        PreviousCommand.NotifyCanExecuteChanged();
        MarkCurrentSlideSeen();
    }

    private void ReplaceSlides(
        IEnumerable<StorySlide> slides,
        bool resetIndex,
        int startIndex = 0,
        bool notifyReload = true)
    {
        var list = slides.ToList();
        var index = resetIndex
            ? Math.Clamp(startIndex, 0, Math.Max(0, list.Count - 1))
            : Math.Clamp(CurrentSlideIndex, 0, Math.Max(0, list.Count - 1));

        // استبدال المجموعة بالكامل يفرض إعادة ربط ItemsControl (UniformGrid لا يوثق Clear/Add دائماً).
        Slides = new ObservableCollection<StorySlide>(list);
        ProgressItems = new ObservableCollection<StoryProgressItem>(
            list.Select(_ => new StoryProgressItem()));

        CurrentSlideIndex = index;
        CurrentSlide = list.Count > 0 ? list[index] : null;
        CanReplay = list.Count > 1;
        CurrentFraction = 0;
        SyncProgress();
        OnPropertyChanged(nameof(IsLastSlide));
        OnPropertyChanged(nameof(IsClosingSlide));
        OnPropertyChanged(nameof(ShowClosingActions));
        PlaybackReset?.Invoke(this, EventArgs.Empty);

        if (notifyReload)
            SlidesReloaded?.Invoke(this, EventArgs.Empty);
    }

    // ───────────── Navigation ─────────────

    [RelayCommand]
    private void Next()
    {
        if (Slides.Count == 0 || CurrentSlideIndex >= Slides.Count - 1)
            return;

        GoTo(CurrentSlideIndex + 1);
    }

    [RelayCommand]
    private void Previous()
    {
        if (Slides.Count == 0 || CurrentSlideIndex <= 0)
        {
            PlaybackReset?.Invoke(this, EventArgs.Empty);
            return;
        }

        GoTo(CurrentSlideIndex - 1);
    }

    private void GoTo(int index)
    {
        if (Slides.Count == 0)
            return;

        var clamped = Math.Clamp(index, 0, Slides.Count - 1);
        var slide = Slides[clamped];
        var indexChanged = clamped != CurrentSlideIndex;
        var slideChanged = !ReferenceEquals(CurrentSlide, slide);

        CurrentSlideIndex = clamped;
        if (slideChanged)
            CurrentSlide = slide;

        CurrentFraction = 0;
        SyncProgress();
        OnPropertyChanged(nameof(IsLastSlide));
        OnPropertyChanged(nameof(IsClosingSlide));
        OnPropertyChanged(nameof(ShowClosingActions));

        if (indexChanged || slideChanged)
            PlaybackReset?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void Close()
    {
        CancelAll();
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void PauseHold()
    {
        _holdPaused = true;
        UpdatePaused();
    }

    [RelayCommand]
    private void ResumeHold()
    {
        _holdPaused = false;
        UpdatePaused();
    }

    [RelayCommand]
    private void TogglePause()
    {
        _userPaused = !_userPaused;
        UpdatePaused();
    }

    private void UpdatePaused() => IsPaused = _holdPaused || _userPaused;

    [RelayCommand]
    private void Replay()
    {
        if (Slides.Count == 0)
            return;

        _holdPaused = false;
        _userPaused = false;
        UpdatePaused();
        GoTo(0);
        PlaybackReset?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private async Task SelectPeriodAsync(StoryPeriodKind kind)
    {
        if (kind == PeriodKind && HasData)
            return;

        PeriodKind = kind;
        await LoadAsync();
    }

    [RelayCommand]
    private async Task RetryAsync() => await LoadAsync();

    partial void OnPeriodKindChanged(StoryPeriodKind value)
    {
        OnPropertyChanged(nameof(IsWeek));
        OnPropertyChanged(nameof(IsMonth));
        OnPropertyChanged(nameof(IsYear));
    }

    partial void OnCurrentSlideChanged(StorySlide? value)
    {
        OnPropertyChanged(nameof(IsClosingSlide));
        OnPropertyChanged(nameof(ShowClosingActions));
        MarkCurrentSlideSeen();
    }

    private void MarkCurrentSlideSeen()
    {
        if (CurrentSlide is null || _currentUser.UserId is not int userId)
            return;

        var key = MonthlyStorySeenKeys.Build(userId, PeriodKind, _seenPeriodFrom, CurrentSlide.Kind);
        var existing = _preferences.Current.SeenMonthlyStoryKeys;
        if (existing.Contains(key, StringComparer.Ordinal))
            return;

        _preferences.Update(p =>
        {
            if (!p.SeenMonthlyStoryKeys.Contains(key, StringComparer.Ordinal))
                p.SeenMonthlyStoryKeys.Add(key);
        });

        SlideSeen?.Invoke(this, CurrentSlide.Kind);
    }

    partial void OnReduceMotionChanged(bool value) => OnPropertyChanged(nameof(MotionEnabled));

    // ───────────── Progress ─────────────

    /// <summary>تُستدعى من مؤقت النافذة: نسبة اكتمال الشريحة الحالية (0..1).</summary>
    public void SetCurrentFraction(double fraction)
    {
        CurrentFraction = Math.Clamp(fraction, 0d, 1d);
        SyncProgress();
    }

    private void SyncProgress()
    {
        for (var i = 0; i < ProgressItems.Count; i++)
        {
            ProgressItems[i].Fraction = i < CurrentSlideIndex
                ? 1d
                : i == CurrentSlideIndex
                    ? (AutoPlay ? CurrentFraction : 1d)
                    : 0d;
        }
    }

    partial void OnCurrentSlideIndexChanged(int value)
    {
        CurrentFraction = 0;
        SyncProgress();
    }

    // ───────────── Export ─────────────

    private bool CanExportNow() => CanExport && HasData && !IsExporting;

    partial void OnHasDataChanged(bool value) => NotifyExportCommands();

    partial void OnIsExportingChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowClosingActions));
        NotifyExportCommands();
    }

    private void NotifyExportCommands()
    {
        SavePdfCommand.NotifyCanExecuteChanged();
        ShareImageCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanExportNow))]
    private async Task SavePdfAsync()
    {
        if (!CanExportNow() || _lastResult is null)
            return;

        try
        {
            var range = MonthlyBusinessStoryPeriodHelper.Resolve(PeriodKind, _anchorDate);
            var from = _lastResult.From == default ? range.From : _lastResult.From;
            var to = _lastResult.To == default ? range.To : _lastResult.To;

            var path = _export.PromptSavePath(
                MonthlyBusinessStoryExportNaming.BuildFileName(PeriodKind, from, to, "pdf"),
                "PDF (*.pdf)|*.pdf", ".pdf");
            if (path is null)
                return;

            var input = new MonthlyBusinessStoryPdfInput
            {
                CompanyName = CompanyName,
                LogoBytes = _lastResult.LogoBytes ?? PrintBrandingProvider.Current.ThermalLogoData,
                Title = TitleArabic,
                PeriodKind = PeriodKind,
                From = from,
                To = to,
                Slides = Slides.ToList()
            };

            var bytes = await Task.Run(() => _export.BuildPdf(input));
            await _export.SaveBytesAsync(path, bytes, _lifetimeCts.Token);
            await WriteAuditAsync("تصدير قصة النشاط PDF", System.IO.Path.GetFileName(path), CancellationToken.None);
            _toast.ShowSuccess("تم حفظ ملف PDF");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Debug.WriteLine($"[MonthlyStory] pdf failed: {ex}");
            _toast.ShowError("تعذّر إنشاء ملف PDF");
        }
    }

    [RelayCommand(CanExecute = nameof(CanExportNow))]
    private async Task ShareImageAsync()
    {
        if (!CanExportNow())
            return;

        try
        {
            IsExporting = true;
            var dispatcher = Application.Current.Dispatcher;
            // نترك الواجهة تخفي الأزرار قبل الالتقاط.
            await dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);

            var visual = SlideVisualProvider?.Invoke();
            if (visual is null)
                return;

            var bytes = _export.RenderPng(visual, 192);
            IsExporting = false;

            var range = MonthlyBusinessStoryPeriodHelper.Resolve(PeriodKind, _anchorDate);
            var from = _lastResult?.From is { } f && f != default ? f : range.From;
            var to = _lastResult?.To is { } t && t != default ? t : range.To;

            var path = _export.PromptSavePath(
                MonthlyBusinessStoryExportNaming.BuildFileName(PeriodKind, from, to, "png"),
                "PNG (*.png)|*.png", ".png");
            if (path is null)
                return;

            await _export.SaveBytesAsync(path, bytes, _lifetimeCts.Token);
            TryCopyToClipboard(bytes);
            await WriteAuditAsync("مشاركة صورة قصة النشاط", System.IO.Path.GetFileName(path), CancellationToken.None);
            _toast.ShowSuccess("تم حفظ الصورة ونسخها للحافظة");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Debug.WriteLine($"[MonthlyStory] image failed: {ex}");
            _toast.ShowError("تعذّر إنشاء الصورة");
        }
        finally
        {
            IsExporting = false;
        }
    }

    private static void TryCopyToClipboard(byte[] png)
    {
        try
        {
            using var stream = new System.IO.MemoryStream(png);
            var image = new System.Windows.Media.Imaging.BitmapImage();
            image.BeginInit();
            image.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            Clipboard.SetImage(image);
        }
        catch
        {
            // الحافظة قد تكون مشغولة — الحفظ إلى ملف كافٍ.
        }
    }

    // ───────────── Format helpers ─────────────

    public static string FormatIqd(decimal amount) => StoryFormat.Iqd(amount);
    public static string FormatUsd(decimal amount) => StoryFormat.Usd(amount);
    public static string FormatPercent(decimal? value) => StoryFormat.Percent(value);
    public static string FormatDate(DateTime value) => StoryFormat.Date(value);

    // ───────────── Audit ─────────────

    private async Task WriteAuditAsync(string description, string details, CancellationToken cancellationToken)
    {
        if (_currentUser.UserId is not int userId)
            return;

        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
            await db.AuditLogs.AddAsync(new AuditLog
            {
                UserId = userId,
                Action = AuditAction.Add,
                EntityName = "MonthlyBusinessStory",
                EntityId = 0,
                NewValues = $"{description} — {details}",
                Timestamp = DateTime.UtcNow,
                CreatedBy = _currentUser.Username,
                CreatedAt = DateTime.UtcNow
            }, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            // التدقيق لا يجب أن يكسر القصة.
            Debug.WriteLine($"[MonthlyStory] audit skipped: {ex.Message}");
        }
    }

    // ───────────── Lifetime ─────────────

    private void CancelAll()
    {
        try { _loadCts?.Cancel(); } catch (ObjectDisposedException) { }
        try { _lifetimeCts.Cancel(); } catch (ObjectDisposedException) { }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        CancelAll();
        _loadCts?.Dispose();
        _lifetimeCts.Dispose();
    }
}

