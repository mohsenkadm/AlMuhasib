using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using AlMuhasib.UI.Models;
using AlMuhasib.UI.ViewModels;

namespace AlMuhasib.UI.Views;

public partial class InternalChatView : UserControl
{
    private const double ListPaneDefault = 400;
    private const double ListPaneMin = 320;
    private const double ThreadPaneMin = 380;
    private double _listPaneWidth = ListPaneDefault;
    private double _resizeStartWidth;
    private double _resizeOriginScreenX;
    private FrameworkElement? _clipHost;
    private Window? _hostWindow;
    private bool _fitQueued;

    public InternalChatView()
    {
        InitializeComponent();
        Loaded += (_, _) => BindToHost();
        DataContextChanged += (_, _) => Hook();
        SizeChanged += (_, e) =>
        {
            if (DataContext is InternalChatViewModel vm)
                vm.IsCompact = e.NewSize.Width < 880;
        };
    }

    private void BindToHost()
    {
        _clipHost = FindNamedAncestor("TabContentHost")
                    ?? Window.GetWindow(this)?.Content as FrameworkElement;
        if (_clipHost is not null)
        {
            _clipHost.SizeChanged -= OnHostSizeChanged;
            _clipHost.SizeChanged += OnHostSizeChanged;
        }

        _hostWindow = Window.GetWindow(this);
        if (_hostWindow is not null)
        {
            _hostWindow.SizeChanged -= OnHostSizeChanged;
            _hostWindow.SizeChanged += OnHostSizeChanged;
            if (_hostWindow.DataContext is INotifyPropertyChanged notify)
            {
                notify.PropertyChanged -= OnShellPropertyChanged;
                notify.PropertyChanged += OnShellPropertyChanged;
            }
        }

        QueueFit();
    }

    private void OnHostSizeChanged(object sender, SizeChangedEventArgs e) => QueueFit();

    private void OnShellPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainWindowViewModel.MainContentZoom))
            QueueFit();
    }

    private void QueueFit()
    {
        if (_fitQueued)
            return;
        _fitQueued = true;
        _ = Dispatcher.InvokeAsync(() =>
        {
            _fitQueued = false;
            FitToVisibleArea();
        }, DispatcherPriority.Loaded);
    }

    /// <summary>
    /// حجم ContentControl يتبع المحتوى، وScrollViewer عندها لا يأخذ ارتفاعاً فيُقص صف الشخص.
    /// الارتفاع يُؤخذ من منطقة التبويب التي تقص المحتوى فعلياً.
    /// </summary>
    private void FitToVisibleArea()
    {
        ClearValue(WidthProperty);
        ClearValue(MaxHeightProperty);
        if (!IsLoaded || _clipHost is null || _clipHost.ActualHeight < 1)
            return;

        double top;
        try
        {
            top = TransformToAncestor(_clipHost).Transform(new Point(0, 0)).Y;
        }
        catch (InvalidOperationException)
        {
            return;
        }

        if (top < 0)
            top = 0;

        var bottomInset = _clipHost is Control control
            ? control.Padding.Bottom
            : _clipHost is Border border
                ? border.Padding.Bottom
                : 0;

        var zoom = 1.0;
        if (_hostWindow?.DataContext is MainWindowViewModel shell && shell.MainContentZoom > 0.2)
            zoom = shell.MainContentZoom;

        var available = (_clipHost.ActualHeight - top - bottomInset - 6) / zoom;
        if (available < 160 || double.IsNaN(available) || double.IsInfinity(available))
            return;

        if (Math.Abs(Height - available) > 0.5)
            Height = available;
    }

    private FrameworkElement? FindNamedAncestor(string name)
    {
        DependencyObject? current = VisualTreeHelper.GetParent(this);
        while (current is not null)
        {
            if (current is FrameworkElement element && element.Name == name)
                return element;
            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }

    private void Hook()
    {
        if (DataContext is not InternalChatViewModel vm)
            return;
        vm.ScrollToEndRequested -= OnScroll;
        vm.ScrollToEndRequested += OnScroll;
        vm.ThreadChanged -= OnThreadChanged;
        vm.ThreadChanged += OnThreadChanged;
        ApplyPanes(vm);
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(InternalChatViewModel.ShowConversationList)
                or nameof(InternalChatViewModel.ShowThread))
                ApplyPanes(vm);
            if (e.PropertyName == nameof(InternalChatViewModel.IsPickerOpen) && vm.IsPickerOpen)
                AnimatePicker();
        };
    }

    private void ApplyPanes(InternalChatViewModel vm)
    {
        var both = vm.ShowConversationList && vm.ShowThread && !vm.IsCompact;
        ListColumn.MinWidth = both ? ListPaneMin : 0;
        ListColumn.Width = vm.ShowConversationList
            ? both ? new GridLength(_listPaneWidth) : new GridLength(1, GridUnitType.Star)
            : new GridLength(0);
        GapColumn.Width = both ? new GridLength(14) : new GridLength(0);
        ThreadColumn.Width = vm.ShowThread ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        PaneSplitter.Visibility = both ? Visibility.Visible : Visibility.Collapsed;
    }

    private void PaneSplitter_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount < 2)
            return;
        _listPaneWidth = ListPaneDefault;
        ListColumn.Width = new GridLength(_listPaneWidth);
        e.Handled = true;
    }

    private void ConversationScroll_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.NewSize.Width > 80)
            ConversationList.Width = Math.Max(80, e.NewSize.Width - 12);
    }

    private void PaneSplitter_DragStarted(object sender, System.Windows.Controls.Primitives.DragStartedEventArgs e)
    {
        _resizeStartWidth = _listPaneWidth;
        _resizeOriginScreenX = PointToScreen(Mouse.GetPosition(this)).X;
    }

    private void PaneSplitter_DragDelta(object sender, System.Windows.Controls.Primitives.DragDeltaEventArgs e)
    {
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        if (dpi < 0.25)
            dpi = 1;

        var currentScreenX = PointToScreen(Mouse.GetPosition(this)).X;
        // القائمة على اليمين: السحب نحو اليسار يوسّعها، والسحب نحو اليمين يضيّقها.
        var delta = (_resizeOriginScreenX - currentScreenX) / dpi;
        var max = Math.Max(ListPaneMin, ActualWidth - ThreadPaneMin);
        _listPaneWidth = Math.Clamp(_resizeStartWidth + delta, ListPaneMin, max);
        ListColumn.Width = new GridLength(_listPaneWidth);
    }

    private void PaneSplitter_DragCompleted(object sender, System.Windows.Controls.Primitives.DragCompletedEventArgs e)
    {
        if (e.Canceled)
        {
            _listPaneWidth = _resizeStartWidth;
            ListColumn.Width = new GridLength(_listPaneWidth);
        }
    }

    private void OnScroll(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(MessageScroll.ScrollToEnd, System.Windows.Threading.DispatcherPriority.ContextIdle);
    }

    private void OnThreadChanged(object? sender, EventArgs e)
    {
        if (ThreadRoot is null)
            return;
        ThreadRoot.Opacity = 1;
        ThreadShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(280))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
        ThreadRoot.BeginAnimation(OpacityProperty, new DoubleAnimation(0.55, 1, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        });
    }

    private void AnimatePicker()
    {
        PickerScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, 1, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
        PickerScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, 1, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
    }

    private void Bubble_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement element || element.DataContext is not ChatMessageItem item || !item.ShouldAnimate)
            return;

        item.ShouldAnimate = false;
        element.Opacity = 1;
        var shift = new TranslateTransform(0, 16);
        element.RenderTransform = shift;
        element.RenderTransformOrigin = new Point(element.HorizontalAlignment == HorizontalAlignment.Left ? 0 : 1, 1);
        shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(16, 0, TimeSpan.FromMilliseconds(320))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
        element.BeginAnimation(OpacityProperty, new DoubleAnimation(0.2, 1, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        });
    }

    private void Composer_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None)
            return;
        if (DataContext is InternalChatViewModel vm && vm.SendCommand.CanExecute(null))
            vm.SendCommand.Execute(null);
        e.Handled = true;
    }
}
