using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Animation;
using Qaid.Widgets.Catalog;
using Qaid.Widgets.Models;
using Qaid.Widgets.Presentation;
using Qaid.WidgetHost.Native;

namespace Qaid.WidgetHost;

public partial class WidgetWindow : Window
{
    private readonly HostController _host;
    private WidgetInstanceSettings _instance;
    private WidgetGlobalSettings _settings;
    private WidgetSnapshot? _snapshot;
    private bool _dragging;
    private bool _pressed;
    private System.Windows.Point _pressPoint;
    private System.Windows.Point _dragScreenStart;
    private double _dragLeftStart;
    private double _dragTopStart;

    public WidgetWindow(HostController host, WidgetInstanceSettings instance, WidgetGlobalSettings settings)
    {
        InitializeComponent();
        _host = host;
        _instance = instance;
        _settings = settings;
        ApplySize();
        BindLoading();
        Left = instance.X;
        Top = instance.Y;
        Loaded += (_, _) =>
        {
            AcrylicHelper.HideFromTaskbar(this);
            AcrylicHelper.Apply(this, settings.GlassMode, settings.UseDarkTheme, instance.Opacity);
            ApplyRoundedClip();
            AnimateIn();
        };
        SizeChanged += (_, _) => ApplyRoundedClip();
    }

    public string InstanceId => _instance.InstanceId;
    public string WidgetId => _instance.WidgetId;

    public void ApplySettings(WidgetInstanceSettings instance, WidgetGlobalSettings settings)
    {
        _instance = instance;
        _settings = settings;
        ApplySize();
        Left = instance.X;
        Top = instance.Y;
        Topmost = settings.LayerMode == WidgetLayerMode.AboveWindows;
        AcrylicHelper.Apply(this, settings.GlassMode, settings.UseDarkTheme, instance.Opacity);
        ApplyRoundedClip();
        if (_snapshot is not null)
            Bind(_snapshot);
    }

    public void Bind(WidgetSnapshot snapshot)
    {
        _snapshot = snapshot;
        Face.Bind(snapshot, _instance, _settings.UseDarkTheme, compactPreview: false, showFooter: true);
        Topmost = _settings.LayerMode == WidgetLayerMode.AboveWindows;
    }

    public void Pulse() => Face.Pulse();

    private void ApplySize()
    {
        var (width, height) = WidgetMetrics.GetSize(_instance);
        Width = width;
        Height = height;
        ApplyRoundedClip();
    }

    private void ApplyRoundedClip()
    {
        if (WidgetMetrics.IsShortcut(_instance.WidgetId))
        {
            AcrylicHelper.ClearRoundedClip(this);
            return;
        }

        var radius = _instance.DisplayStyle == WidgetDisplayStyle.Compact ? 16 : 20;
        AcrylicHelper.ClipRoundedCorners(this, radius);
    }

    private void AnimateIn()
    {
        Opacity = 0;
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        });
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is System.Windows.Controls.Button)
            return;

        if (WidgetMetrics.IsShortcut(_instance.WidgetId))
        {
            _pressed = true;
            _dragging = false;
            _pressPoint = e.GetPosition(this);
            _dragScreenStart = PointToScreen(_pressPoint);
            _dragLeftStart = Left;
            _dragTopStart = Top;
            CaptureMouse();
            e.Handled = true;
            return;
        }

        if (IsShortcutSource(e.OriginalSource as DependencyObject))
            return;
        _dragging = true;
        DragMove();
    }

    private void Window_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!WidgetMetrics.IsShortcut(_instance.WidgetId) || !_pressed || e.LeftButton != MouseButtonState.Pressed)
            return;

        if (!_dragging)
        {
            var point = e.GetPosition(this);
            if (Math.Abs(point.X - _pressPoint.X) < 6 && Math.Abs(point.Y - _pressPoint.Y) < 6)
                return;
            _dragging = true;
        }

        MoveShortcutToCursor();
        e.Handled = true;
    }

    private async void Window_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (WidgetMetrics.IsShortcut(_instance.WidgetId))
        {
            var dragged = _dragging;
            var pressed = _pressed;
            EndShortcutGesture();
            if (dragged)
                SaveDroppedPosition();
            else if (pressed)
                await OpenShortcutAsync();
            return;
        }

        if (!_dragging)
            return;
        _dragging = false;
        _host.SavePosition(_instance.InstanceId, Left, Top);
    }

    private void Window_LostMouseCapture(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!WidgetMetrics.IsShortcut(_instance.WidgetId) || !_pressed)
            return;
        if (Mouse.LeftButton == MouseButtonState.Pressed)
            return;

        var dragged = _dragging;
        EndShortcutGesture();
        if (dragged)
            SaveDroppedPosition();
    }

    private void EndShortcutGesture()
    {
        _pressed = false;
        _dragging = false;
        if (IsMouseCaptured)
            ReleaseMouseCapture();
    }

    private void MoveShortcutToCursor()
    {
        var screen = PointToScreen(Mouse.GetPosition(this));
        var source = PresentationSource.FromVisual(this);
        var fromDevice = source?.CompositionTarget?.TransformFromDevice ?? System.Windows.Media.Matrix.Identity;
        var current = fromDevice.Transform(screen);
        var start = fromDevice.Transform(_dragScreenStart);
        Left = _dragLeftStart + (current.X - start.X);
        Top = _dragTopStart + (current.Y - start.Y);
    }

    private void SaveDroppedPosition()
    {
        var area = WidgetDesktopBounds.GetWorkArea(_settings.MonitorIndex);
        var (width, height) = WidgetMetrics.GetSize(_instance);
        var clamped = WidgetLayoutMath.ClampToCanvas(Left - area.Left, Top - area.Top, width, height, area.Width, area.Height);
        Left = area.Left + clamped.X;
        Top = area.Top + clamped.Y;
        _host.SavePosition(_instance.InstanceId, Left, Top);
    }

    private void Window_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        var menu = new System.Windows.Controls.ContextMenu();
        menu.Items.Add(Item("تحديث الآن", () => _ = _host.RefreshWidgetAsync(_instance.WidgetId, true)));
        menu.Items.Add(Item("صغير", () => _host.ChangeSize(_instance.InstanceId, WidgetSize.Small)));
        menu.Items.Add(Item("متوسط", () => _host.ChangeSize(_instance.InstanceId, WidgetSize.Medium)));
        menu.Items.Add(Item("كبير", () => _host.ChangeSize(_instance.InstanceId, WidgetSize.Large)));
        menu.Items.Add(Item("إخفاء", () => _host.HideWidget(_instance.InstanceId)));
        if (!string.IsNullOrWhiteSpace(_snapshot?.TargetScreen))
            menu.Items.Add(Item("فتح الشاشة المرتبطة", () => _ = _host.OpenScreenAsync(_snapshot!.TargetScreen!)));
        menu.Items.Add(Item("إعدادات الودجات في قيد", () => _ = _host.OpenScreenAsync("DesktopWidgets")));
        menu.IsOpen = true;
    }

    private void BindLoading()
    {
        var def = WidgetCatalog.Find(_instance.WidgetId);
        Bind(new WidgetSnapshot
        {
            WidgetId = _instance.WidgetId,
            Title = def?.Title ?? "ودجت قيد",
            PrimaryText = "…",
            SecondaryText = "جاري التحميل",
            TargetScreen = def?.TargetScreen
        });
    }

    private static bool IsShortcutSource(DependencyObject? current)
    {
        while (current is not null)
        {
            if (current is FrameworkElement { Cursor: not null } element && element.Cursor == System.Windows.Input.Cursors.Hand)
                return true;
            current = System.Windows.Media.VisualTreeHelper.GetParent(current);
        }
        return false;
    }

    private async Task OpenShortcutAsync()
    {
        var screen = WidgetCatalog.Find(_instance.WidgetId)?.TargetScreen ?? _snapshot?.TargetScreen;
        if (!string.IsNullOrWhiteSpace(screen))
            await _host.OpenScreenAsync(screen);
    }

    private static System.Windows.Controls.MenuItem Item(string header, Action action)
    {
        var item = new System.Windows.Controls.MenuItem { Header = header };
        item.Click += (_, _) => action();
        return item;
    }
}
