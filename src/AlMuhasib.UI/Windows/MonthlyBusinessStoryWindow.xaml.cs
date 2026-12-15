using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using AlMuhasib.Core.Models.MonthlyBusinessStory;
using AlMuhasib.UI.Helpers;
using AlMuhasib.UI.Services;
using AlMuhasib.UI.ViewModels;

namespace AlMuhasib.UI.Windows;

public partial class MonthlyBusinessStoryWindow : Window
{
    private const int TickMilliseconds = 40;
    private const int HoldDelayMilliseconds = 180;

    private readonly ISessionActivityService _sessionActivity;
    private readonly IToastNotificationService _toast;
    private readonly DispatcherTimer _tickTimer;
    private readonly DispatcherTimer _holdTimer;
    private readonly Stopwatch _clock = new();

    private MonthlyBusinessStoryViewModel? _viewModel;
    private FrameworkElement? _pressedZone;
    private bool _holding;
    private long _lastTickMs;
    private double _elapsedMs;
    private int _lastIndex;
    private bool _closed;

    public MonthlyBusinessStoryWindow(
        ISessionActivityService sessionActivity,
        IToastNotificationService toast)
    {
        _sessionActivity = sessionActivity;
        _toast = toast;
        InitializeComponent();

        _tickTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(TickMilliseconds)
        };
        _tickTimer.Tick += OnTick;

        _holdTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(HoldDelayMilliseconds)
        };
        _holdTimer.Tick += OnHoldTimerTick;

        PreviewKeyDown += OnPreviewKeyDown;
        PreviewMouseDown += (_, _) => _sessionActivity.RecordActivity();
        PreviewMouseMove += (_, _) => _sessionActivity.RecordActivity();
        Loaded += OnLoaded;
        Closed += OnClosed;
    }

    public void Initialize(MonthlyBusinessStoryViewModel viewModel)
    {
        _viewModel = viewModel;
        DataContext = viewModel;
        _lastIndex = viewModel.CurrentSlideIndex;

        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        viewModel.CloseRequested += OnCloseRequested;
        viewModel.PlaybackReset += OnPlaybackReset;
        viewModel.SlidesReloaded += OnSlidesReloaded;
        viewModel.SlideVisualProvider = () => ExportSurface;

        var owner = Application.Current?.MainWindow;
        if (owner is not null && owner.IsLoaded && !ReferenceEquals(owner, this))
            Owner = owner;

        WindowState = WindowState.Maximized;
        _toast.AttachOverlayHost(StoryToastHost);
        _sessionActivity.RecordActivity();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Focus();
        _clock.Restart();
        _lastTickMs = 0;
        _elapsedMs = 0;
        _tickTimer.Start();
        AnimateSlideEntrance(forward: true);
        UpdateConfetti();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        if (_closed)
            return;

        _closed = true;
        _tickTimer.Stop();
        _holdTimer.Stop();
        _tickTimer.Tick -= OnTick;
        _holdTimer.Tick -= OnHoldTimerTick;
        _clock.Stop();

        Confetti.Stop();
        ClearSlideAnimations();

        _pressedZone?.ReleaseMouseCapture();
        _pressedZone = null;

        _toast.DetachOverlayHost();

        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _viewModel.CloseRequested -= OnCloseRequested;
            _viewModel.PlaybackReset -= OnPlaybackReset;
            _viewModel.SlidesReloaded -= OnSlidesReloaded;
            _viewModel.SlideVisualProvider = null;
            _viewModel.Dispose();
            _viewModel = null;
        }
    }

    private void OnSlidesReloaded(object? sender, EventArgs e)
    {
        if (_closed || _viewModel is null)
            return;

        // الاعتماد على Binding فقط — لا تُقطع ItemsSource يدوياً.
        ClearSlideAnimations();
        SlideHost.Opacity = 1;
        if (SlideHost.RenderTransform is TranslateTransform tt)
            tt.X = 0;
        TintLayer.Opacity = 1;
        _lastIndex = _viewModel.CurrentSlideIndex;
        _elapsedMs = 0;
        _lastTickMs = _clock.ElapsedMilliseconds;
        UpdateConfetti();
    }

    private void OnCloseRequested(object? sender, EventArgs e)
    {
        if (!_closed)
            Close();
    }

    private void OnTick(object? sender, EventArgs e)
    {
        var vm = _viewModel;
        var now = _clock.ElapsedMilliseconds;
        var delta = now - _lastTickMs;
        _lastTickMs = now;

        if (vm is null || vm.IsLoading || vm.Slides.Count == 0)
            return;

        if (vm.IsPaused || vm.IsExporting || !vm.AutoPlay || !IsActive)
            return;

        var durationMs = Math.Max(1, vm.SlideDurationSeconds) * 1000d;
        _elapsedMs += delta;
        var fraction = Math.Min(1d, _elapsedMs / durationMs);
        vm.SetCurrentFraction(fraction);

        if (fraction >= 1d && !vm.IsLastSlide)
            vm.NextCommand.Execute(null);
    }

    private void OnPlaybackReset(object? sender, EventArgs e)
    {
        _elapsedMs = 0;
        _lastTickMs = _clock.ElapsedMilliseconds;
        _viewModel?.SetCurrentFraction(0);

        // بعد استبدال قائمة الشرائح تأكد أن المحتوى ظاهر (لا يبقى Opacity=0 من أنيميشن قديم).
        ClearSlideAnimations();
        SlideHost.Opacity = 1;
        if (SlideHost.RenderTransform is TranslateTransform tt)
            tt.X = 0;
        TintLayer.Opacity = 1;
        if (_viewModel is not null)
            _lastIndex = _viewModel.CurrentSlideIndex;

        UpdateConfetti();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_closed || _viewModel is null)
            return;

        if (e.PropertyName is not (
            nameof(MonthlyBusinessStoryViewModel.CurrentSlide)
            or nameof(MonthlyBusinessStoryViewModel.CurrentSlideIndex)))
            return;

        var index = _viewModel.CurrentSlideIndex;
        var indexChanged = index != _lastIndex;
        var forward = index >= _lastIndex;
        _lastIndex = index;

        _elapsedMs = 0;
        _lastTickMs = _clock.ElapsedMilliseconds;

        if (indexChanged || e.PropertyName == nameof(MonthlyBusinessStoryViewModel.CurrentSlide))
            AnimateSlideEntrance(forward);

        UpdateConfetti();
    }

    private void ClearSlideAnimations()
    {
        SlideHost.BeginAnimation(OpacityProperty, null);
        TintLayer.BeginAnimation(OpacityProperty, null);
        if (SlideHost.RenderTransform is TranslateTransform tt)
            tt.BeginAnimation(TranslateTransform.XProperty, null);
    }

    private void AnimateSlideEntrance(bool forward)
    {
        ClearSlideAnimations();

        if (_viewModel is null || !_viewModel.MotionEnabled)
        {
            SlideHost.Opacity = 1;
            if (SlideHost.RenderTransform is TranslateTransform ttIdle)
                ttIdle.X = 0;
            TintLayer.Opacity = 1;
            return;
        }

        // انتقال سريع خفيف (~220ms) بأسلوب Stories.
        if (SlideHost.RenderTransform is not TranslateTransform tt)
        {
            SlideHost.Opacity = 1;
            return;
        }

        var fromX = forward ? 28.0 : -28.0;
        tt.X = fromX;
        SlideHost.Opacity = 0;

        SlideHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
        tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(fromX, 0, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
        TintLayer.BeginAnimation(OpacityProperty, new DoubleAnimation(0.35, 1, TimeSpan.FromMilliseconds(240))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
    }

    private void UpdateConfetti()
    {
        if (_viewModel is { MotionEnabled: true, CurrentSlide: NetProfitSlide { IsBestHistorical: true } })
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (!_closed && _viewModel is { CurrentSlide: NetProfitSlide { IsBestHistorical: true } })
                    Confetti.Start();
            }));
        }
        else
        {
            Confetti.Stop();
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        _sessionActivity.RecordActivity();
        var vm = _viewModel;
        if (vm is null)
            return;

        switch (e.Key)
        {
            case Key.Escape:
                vm.CloseCommand.Execute(null);
                e.Handled = true;
                break;
        }

        if (vm.IsLoading)
            return;

        switch (e.Key)
        {
            // في واجهة RTL: سهم اليمين = السابق، سهم اليسار = التالي.
            case Key.Right:
            case Key.Up:
            case Key.PageUp:
            case Key.Back:
                vm.PreviousCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Left:
            case Key.Down:
            case Key.PageDown:
                vm.NextCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Space:
            case Key.P:
                vm.TogglePauseCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }

    private void Zone_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement zone)
            return;

        _pressedZone = zone;
        _holding = false;
        zone.CaptureMouse();
        _holdTimer.Stop();
        _holdTimer.Start();
        e.Handled = true;
    }

    private void Zone_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_pressedZone is null)
            return;

        FinishZonePress(navigate: true);
        e.Handled = true;
    }

    private void Zone_MouseLeave(object sender, MouseEventArgs e)
    {
        // إذا غادر المؤشر أثناء الضغط دون رفع الزر، لا نتنقل ونستأنف العرض.
        if (_pressedZone is not null && e.LeftButton == MouseButtonState.Pressed)
            FinishZonePress(navigate: false);
    }

    private void FinishZonePress(bool navigate)
    {
        _holdTimer.Stop();
        var zone = _pressedZone;
        if (zone is null)
            return;

        _pressedZone = null;
        if (zone.IsMouseCaptured)
            zone.ReleaseMouseCapture();

        var vm = _viewModel;
        if (_holding)
        {
            _holding = false;
            vm?.ResumeHoldCommand.Execute(null);
            return;
        }

        if (!navigate || vm is null)
            return;

        // PreviousZone على يمين الشاشة، NextZone على يسارها (RTL).
        if (ReferenceEquals(zone, PreviousZone))
            vm.PreviousCommand.Execute(null);
        else
            vm.NextCommand.Execute(null);
    }

    private void OnHoldTimerTick(object? sender, EventArgs e)
    {
        _holdTimer.Stop();
        if (_pressedZone is null)
            return;

        _holding = true;
        _viewModel?.PauseHoldCommand.Execute(null);
    }
}
