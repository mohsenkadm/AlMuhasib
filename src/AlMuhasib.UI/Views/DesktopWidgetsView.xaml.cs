using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using AlMuhasib.UI.ViewModels;
using Qaid.Widgets.Catalog;
using Qaid.Widgets.Config;
using Qaid.Widgets.Models;
using Qaid.Widgets.Presentation;

namespace AlMuhasib.UI.Views;

public partial class DesktopWidgetsView : UserControl
{
    private DesktopWidgetsViewModel? _vm;
    private DesktopWidgetDesignerWindow? _designerWindow;
    private DesktopWidgetPreviewWindow? _previewWindow;
    private string? _dragInstanceId;
    private string? _resizeInstanceId;
    private Point _dragStart;
    private Point _tileStart;
    private Size _resizeStart;
    private double _dragLeft;
    private double _dragTop;
    private double _resizeWidth;
    private double _resizeHeight;
    private bool _dragging;
    private bool _resizing;

    public DesktopWidgetsView()
    {
        InitializeComponent();
        Unloaded += Root_Unloaded;
        LayoutCanvas.MouseMove += LayoutCanvas_MouseMove;
        LayoutCanvas.MouseLeftButtonUp += LayoutCanvas_MouseLeftButtonUp;
        LayoutCanvas.LostMouseCapture += LayoutCanvas_LostMouseCapture;
    }

    private async void Root_Loaded(object sender, RoutedEventArgs e)
    {
        AttachViewModel(DataContext as DesktopWidgetsViewModel);
        if (_vm is not null)
            await _vm.InitializeAsync();
        ApplyWallpaper();
        RenderLayout();
        RenderGalleryPreviews();
        SyncDialogs();
    }

    private void Root_Unloaded(object sender, RoutedEventArgs e)
    {
        if (_vm?.IsPreviewOpen == true)
            _vm.ClosePreviewCommand.Execute(null);
        if (_vm?.IsDesignerOpen == true)
            _vm.CancelDesignerCommand.Execute(null);
        ClosePreviewWindow();
        CloseDesignerWindow();
    }

    private void Root_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e) =>
        AttachViewModel(e.NewValue as DesktopWidgetsViewModel);

    private void AttachViewModel(DesktopWidgetsViewModel? vm)
    {
        if (_vm is not null)
            _vm.PropertyChanged -= ViewModel_PropertyChanged;
        _vm = vm;
        if (_vm is not null)
            _vm.PropertyChanged += ViewModel_PropertyChanged;
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_dragging || _resizing)
            return;

        if (e.PropertyName == nameof(DesktopWidgetsViewModel.SelectedLayoutInstanceId))
        {
            ApplySelectionChrome();
            return;
        }

        if (e.PropertyName is nameof(DesktopWidgetsViewModel.LayoutRevision)
            or nameof(DesktopWidgetsViewModel.LayoutDarkTheme)
            or nameof(DesktopWidgetsViewModel.TemporarilyHidden))
        {
            RenderLayout();
        }

        if (e.PropertyName is nameof(DesktopWidgetsViewModel.LayoutWallpaper)
            or nameof(DesktopWidgetsViewModel.LayoutDarkTheme))
        {
            ApplyWallpaper();
        }

        if (e.PropertyName is nameof(DesktopWidgetsViewModel.DesignerRevision)
            or nameof(DesktopWidgetsViewModel.IsPreviewOpen)
            or nameof(DesktopWidgetsViewModel.IsDesignerOpen)
            or nameof(DesktopWidgetsViewModel.PreviewDarkTheme)
            or nameof(DesktopWidgetsViewModel.SelectedWidget))
        {
            RenderGalleryPreviews();
            SyncDialogs();
        }
    }

    private void GalleryCard_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_vm is null || sender is not FrameworkElement { Tag: WidgetGalleryItem item })
            return;
        if (IsFromButton(e.OriginalSource))
            return;
        _vm.SelectWidgetCommand.Execute(item);
    }

    private void LayoutCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_dragging || _resizing)
            return;
        if (e.OriginalSource == LayoutCanvas)
        {
            _vm?.SelectLayoutTile(null);
            ApplySelectionChrome();
        }
    }

    private void RenderGalleryPreviews()
    {
        if (_vm is null)
            return;
        Dispatcher.BeginInvoke(() =>
        {
            foreach (var host in FindVisualChildren<ContentControl>(GalleryHost))
            {
                if (host.Name != "GalleryPreviewHost" || host.DataContext is not WidgetGalleryItem item)
                    continue;
                var def = WidgetCatalog.Find(item.Id);
                if (def is null)
                    continue;
                var instance = (_vm.FindInstanceByWidget(item.Id) ?? WidgetConfigStore.CreateInstance(item.Id, 0, 0, 0)).Clone();
                instance.Size = def.DefaultSize;
                instance.CustomWidth = 0;
                instance.CustomHeight = 0;
                var (width, height) = WidgetMetrics.GetSize(instance);
                var face = host.Content as WidgetFace ?? new WidgetFace();
                face.Width = width;
                face.Height = height;
                face.Bind(_vm.ResolveSnapshot(item.Id), instance, _vm.PreviewDarkTheme, compactPreview: false, showFooter: false);
                host.Width = width;
                host.Height = height;
                host.Content = face;
            }
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void SyncDialogs()
    {
        if (_vm is null)
            return;

        if (_vm.IsPreviewOpen)
            ShowPreviewWindow();
        else
            ClosePreviewWindow();

        if (_vm.IsDesignerOpen)
            ShowDesignerWindow();
        else
            CloseDesignerWindow();
    }

    private void ShowPreviewWindow()
    {
        if (_vm is null)
            return;
        if (_previewWindow is { IsVisible: true })
        {
            _previewWindow.Bind(_vm);
            return;
        }

        _previewWindow = new DesktopWidgetPreviewWindow
        {
            Owner = Window.GetWindow(this),
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        };
        _previewWindow.Bind(_vm);
        _previewWindow.Closed += PreviewWindow_Closed;
        _previewWindow.Show();
        CenterOnScreen(_previewWindow);
        _previewWindow.Activate();
    }

    private void ShowDesignerWindow()
    {
        if (_vm is null)
            return;
        if (_designerWindow is { IsVisible: true })
        {
            _designerWindow.Bind(_vm);
            return;
        }

        _designerWindow = new DesktopWidgetDesignerWindow
        {
            Owner = Window.GetWindow(this),
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        };
        _designerWindow.Bind(_vm);
        _designerWindow.Closed += DesignerWindow_Closed;
        _designerWindow.Show();
        CenterOnScreen(_designerWindow);
        _designerWindow.Activate();
    }

    private void ClosePreviewWindow()
    {
        if (_previewWindow is null)
            return;
        _previewWindow.Closed -= PreviewWindow_Closed;
        _previewWindow.CloseFromViewModel();
        _previewWindow = null;
    }

    private void CloseDesignerWindow()
    {
        if (_designerWindow is null)
            return;
        _designerWindow.Closed -= DesignerWindow_Closed;
        _designerWindow.CloseFromViewModel();
        _designerWindow = null;
    }

    private void PreviewWindow_Closed(object? sender, EventArgs e) => _previewWindow = null;

    private void DesignerWindow_Closed(object? sender, EventArgs e) => _designerWindow = null;

    private static void CenterOnScreen(Window window)
    {
        window.UpdateLayout();
        var area = SystemParameters.WorkArea;
        var width = window.ActualWidth > 0 ? window.ActualWidth : window.Width;
        var height = window.ActualHeight > 0 ? window.ActualHeight : window.Height;
        window.Left = area.Left + Math.Max(0, (area.Width - width) / 2);
        window.Top = area.Top + Math.Max(0, (area.Height - height) / 2);
    }

    private void ApplyWallpaper()
    {
        if (_vm is null)
            return;
        WallpaperLayer.Background = (_vm.LayoutWallpaper, _vm.LayoutDarkTheme) switch
        {
            ("Glow", true) => Gradient("#1B2438", "#3A2A28", "#1A2233"),
            ("Glow", false) => Gradient("#F4D7C3", "#E7EEF8", "#F7EFE6"),
            ("Dusk", true) => Gradient("#141A2C", "#243352", "#1A2033"),
            ("Dusk", false) => Gradient("#D9E4F5", "#F3E6D8", "#E7EEF6"),
            ("Mist", true) => Gradient("#1A2230", "#243044", "#1C2433"),
            ("Mist", false) => Gradient("#E8EEF4", "#F7F4EF", "#E4EBF3"),
            (_, true) => Gradient("#182033", "#2A3C63", "#1B2740"),
            _ => Gradient("#CFE3F7", "#F4E4F0", "#DCEBFA")
        };
    }

    private static LinearGradientBrush Gradient(string a, string b, string c) => new()
    {
        StartPoint = new Point(0, 0),
        EndPoint = new Point(1, 1),
        GradientStops =
        [
            new GradientStop((Color)ColorConverter.ConvertFromString(a)!, 0),
            new GradientStop((Color)ColorConverter.ConvertFromString(b)!, 0.55),
            new GradientStop((Color)ColorConverter.ConvertFromString(c)!, 1)
        ]
    };

    private void RenderLayout()
    {
        if (_vm is null)
            return;
        ApplyDesktopSurfaceSize();
        LayoutCanvas.Children.Clear();
        GuideX.Visibility = Visibility.Collapsed;
        GuideY.Visibility = Visibility.Collapsed;

        foreach (var tile in _vm.LayoutTiles.OrderBy(t => t.Order))
        {
            var instance = _vm.FindInstance(tile.InstanceId);
            if (instance is null)
                continue;

            var selected = tile.InstanceId == _vm.SelectedLayoutInstanceId;
            var shortcut = WidgetMetrics.IsShortcut(tile.WidgetId);
            var chrome = new Border
            {
                Width = tile.Width,
                Height = tile.Height,
                CornerRadius = new CornerRadius(shortcut ? 18 : 22),
                BorderThickness = new Thickness(selected ? 2 : 0),
                BorderBrush = selected ? new SolidColorBrush(Color.FromRgb(21, 101, 192)) : Brushes.Transparent,
                Background = Brushes.Transparent,
                Tag = tile.InstanceId,
                Opacity = tile.Hidden || _vm.TemporarilyHidden ? 0.45 : 1,
                Cursor = Cursors.SizeAll
            };

            var face = new WidgetFace { IsHitTestVisible = false };
            face.Bind(_vm.ResolveSnapshot(tile.WidgetId), instance, _vm.LayoutDarkTheme, compactPreview: false, showFooter: true);
            var body = new Grid();
            body.Children.Add(face);
            if (!shortcut)
                body.Children.Add(CreateSizeBadge(tile.Width, tile.Height));
            chrome.Child = body;
            Canvas.SetLeft(chrome, tile.X);
            Canvas.SetTop(chrome, tile.Y);
            Canvas.SetZIndex(chrome, selected ? 1000 : tile.Order);
            chrome.MouseLeftButtonDown += Tile_MouseLeftButtonDown;
            chrome.MouseMove += Tile_MouseMove;
            chrome.MouseLeftButtonUp += Tile_MouseLeftButtonUp;
            LayoutCanvas.Children.Add(chrome);

            if (!selected || shortcut)
                continue;

            foreach (var handle in CreateHandles(tile))
                LayoutCanvas.Children.Add(handle);
        }
    }

    private IEnumerable<FrameworkElement> CreateHandles(WidgetLayoutTile tile)
    {
        (string tag, double x, double y, Cursor cursor)[] spots =
        [
            ("nw", tile.X - 5, tile.Y - 5, Cursors.SizeNWSE),
            ("ne", tile.X + tile.Width - 5, tile.Y - 5, Cursors.SizeNESW),
            ("sw", tile.X - 5, tile.Y + tile.Height - 5, Cursors.SizeNESW),
            ("se", tile.X + tile.Width - 5, tile.Y + tile.Height - 5, Cursors.SizeNWSE)
        ];

        foreach (var spot in spots)
        {
            var handle = new Ellipse
            {
                Width = 12,
                Height = 12,
                Fill = Brushes.White,
                Stroke = new SolidColorBrush(Color.FromRgb(21, 101, 192)),
                StrokeThickness = 2,
                Cursor = spot.cursor,
                Tag = $"{tile.InstanceId}|{spot.tag}"
            };
            Canvas.SetLeft(handle, spot.x);
            Canvas.SetTop(handle, spot.y);
            Canvas.SetZIndex(handle, 1100);
            handle.MouseLeftButtonDown += Handle_MouseLeftButtonDown;
            handle.MouseMove += Handle_MouseMove;
            handle.MouseLeftButtonUp += Handle_MouseLeftButtonUp;
            yield return handle;
        }
    }

    private void Tile_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_vm is null || sender is not FrameworkElement { Tag: string id } tile)
            return;
        _dragInstanceId = id;
        _dragging = true;
        _vm.SelectLayoutTile(id);
        tile = FindTile(id) ?? tile;
        _dragStart = e.GetPosition(LayoutCanvas);
        _tileStart = new Point(Canvas.GetLeft(tile), Canvas.GetTop(tile));
        _dragLeft = _tileStart.X;
        _dragTop = _tileStart.Y;
        LayoutCanvas.CaptureMouse();
        tile.Opacity = 0.88;
        if (tile is Border chrome)
        {
            chrome.BorderThickness = new Thickness(2);
            chrome.BorderBrush = new SolidColorBrush(Color.FromRgb(21, 101, 192));
        }
        Canvas.SetZIndex(tile, 1000);
        e.Handled = true;
    }

    private void Tile_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging || _vm is null || _dragInstanceId is null)
            return;
        MoveDraggedTile(e.GetPosition(LayoutCanvas));
        e.Handled = true;
    }

    private void Tile_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        FinishDrag();
        e.Handled = true;
    }

    private void LayoutCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (_dragging)
            MoveDraggedTile(e.GetPosition(LayoutCanvas));
        else if (_resizing)
            ResizeSelectedTile(e.GetPosition(LayoutCanvas));
    }

    private void LayoutCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragging)
            FinishDrag();
        else if (_resizing)
            FinishResize();
    }

    private void LayoutCanvas_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (Mouse.LeftButton == MouseButtonState.Pressed)
            return;
        if (_dragging)
            FinishDrag();
        else if (_resizing)
            FinishResize();
    }

    private void MoveDraggedTile(Point pos)
    {
        if (_vm is null || _dragInstanceId is null)
            return;
        var tile = FindTile(_dragInstanceId);
        if (tile is null)
            return;
        var raw = new WidgetRect(_dragInstanceId, _tileStart.X + (pos.X - _dragStart.X), _tileStart.Y + (pos.Y - _dragStart.Y), tile.Width, tile.Height);
        var aligned = WidgetLayoutMath.Align(raw, _vm.CurrentRects(_dragInstanceId), CanvasWidth(), CanvasHeight());
        _dragLeft = aligned.X;
        _dragTop = aligned.Y;
        Canvas.SetLeft(tile, aligned.X);
        Canvas.SetTop(tile, aligned.Y);
        MoveHandles(aligned.X, aligned.Y, tile.Width, tile.Height);
        ShowGuides(aligned.GuideX, aligned.GuideY);
    }

    private void FinishDrag()
    {
        if (!_dragging || _vm is null || _dragInstanceId is null)
            return;
        _dragging = false;
        if (LayoutCanvas.IsMouseCaptured)
            LayoutCanvas.ReleaseMouseCapture();
        var tile = FindTile(_dragInstanceId);
        var width = tile?.Width ?? 0;
        var height = tile?.Height ?? 0;
        var drop = WidgetLayoutMath.ClampToCanvas(_dragLeft, _dragTop, width, height, CanvasWidth(), CanvasHeight());
        var id = _dragInstanceId;
        _dragInstanceId = null;
        HideGuides();
        _vm.MoveLayoutTile(id, drop.X, drop.Y);
        if (FindTile(id) is FrameworkElement moved)
            AnimateTile(moved);
    }

    private void Handle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string tag })
            return;
        var parts = tag.Split('|');
        _resizeInstanceId = parts[0];
        _resizing = true;
        _dragStart = e.GetPosition(LayoutCanvas);
        var tile = FindTile(_resizeInstanceId);
        _resizeStart = tile is null ? new Size(240, 160) : new Size(tile.Width, tile.Height);
        _resizeWidth = _resizeStart.Width;
        _resizeHeight = _resizeStart.Height;
        _tileStart = tile is null ? new Point() : new Point(Canvas.GetLeft(tile), Canvas.GetTop(tile));
        LayoutCanvas.CaptureMouse();
        e.Handled = true;
    }

    private void Handle_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_resizing)
            return;
        ResizeSelectedTile(e.GetPosition(LayoutCanvas));
        e.Handled = true;
    }

    private void Handle_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        FinishResize();
        e.Handled = true;
    }

    private void ResizeSelectedTile(Point pos)
    {
        if (_resizeInstanceId is null)
            return;
        var tile = FindTile(_resizeInstanceId);
        if (tile is null)
            return;
        var width = Math.Clamp(_resizeStart.Width + (pos.X - _dragStart.X), 160, Math.Max(160, CanvasWidth() - _tileStart.X));
        var height = Math.Clamp(_resizeStart.Height + (pos.Y - _dragStart.Y), 110, Math.Max(110, CanvasHeight() - _tileStart.Y));
        _resizeWidth = width;
        _resizeHeight = height;
        tile.Width = width;
        tile.Height = height;
        if (tile is Border { Child: Grid body })
        {
            foreach (var child in body.Children.OfType<FrameworkElement>())
            {
                if (child is WidgetFace face)
                {
                    face.Width = width;
                    face.Height = height;
                }
                else if (child is Border { Tag: "size-badge", Child: TextBlock label })
                {
                    label.Text = FormatSize(width, height);
                }
            }
        }
        MoveHandles(_tileStart.X, _tileStart.Y, width, height);
    }

    private void FinishResize()
    {
        if (!_resizing || _vm is null || _resizeInstanceId is null)
            return;
        _resizing = false;
        if (LayoutCanvas.IsMouseCaptured)
            LayoutCanvas.ReleaseMouseCapture();
        var id = _resizeInstanceId;
        _resizeInstanceId = null;
        _vm.ResizeLayoutTile(id, _resizeWidth, _resizeHeight);
    }

    private void ApplySelectionChrome()
    {
        if (_vm is null || _dragging || _resizing)
            return;

        foreach (var handle in LayoutCanvas.Children.OfType<FrameworkElement>().Where(child => child.Tag is string tag && tag.Contains('|')).ToList())
            LayoutCanvas.Children.Remove(handle);

        foreach (var chrome in LayoutCanvas.Children.OfType<Border>().Where(child => child.Tag is string))
        {
            var id = (string)chrome.Tag!;
            var selected = id == _vm.SelectedLayoutInstanceId;
            chrome.BorderThickness = new Thickness(selected ? 2 : 0);
            chrome.BorderBrush = selected ? new SolidColorBrush(Color.FromRgb(21, 101, 192)) : Brushes.Transparent;
            Canvas.SetZIndex(chrome, selected ? 1000 : Canvas.GetZIndex(chrome));
            if (!selected || WidgetMetrics.IsShortcut(_vm.FindInstance(id)?.WidgetId))
                continue;

            var live = new WidgetLayoutTile
            {
                InstanceId = id,
                X = Canvas.GetLeft(chrome),
                Y = Canvas.GetTop(chrome),
                Width = chrome.Width,
                Height = chrome.Height
            };
            foreach (var handle in CreateHandles(live))
                LayoutCanvas.Children.Add(handle);
        }
    }

    private FrameworkElement? FindTile(string instanceId) =>
        LayoutCanvas.Children.OfType<FrameworkElement>().FirstOrDefault(c => Equals(c.Tag, instanceId));

    private void ShowGuides(double? x, double? y)
    {
        if (x is double gx)
        {
            GuideX.X1 = GuideX.X2 = gx;
            GuideX.Y1 = 0;
            GuideX.Y2 = CanvasHeight();
            GuideX.Visibility = Visibility.Visible;
        }
        else GuideX.Visibility = Visibility.Collapsed;

        if (y is double gy)
        {
            GuideY.Y1 = GuideY.Y2 = gy;
            GuideY.X1 = 0;
            GuideY.X2 = CanvasWidth();
            GuideY.Visibility = Visibility.Visible;
        }
        else GuideY.Visibility = Visibility.Collapsed;
    }

    private void HideGuides()
    {
        GuideX.Visibility = Visibility.Collapsed;
        GuideY.Visibility = Visibility.Collapsed;
    }

    private void ApplyDesktopSurfaceSize()
    {
        if (_vm is null)
            return;
        var width = Math.Max(640, _vm.LayoutSurfaceWidth);
        var height = Math.Max(360, _vm.LayoutSurfaceHeight);
        DesktopSurface.Width = width;
        DesktopSurface.Height = height;
        LayoutCanvas.Width = width;
        LayoutCanvas.Height = height;
        WallpaperLayer.Width = width;
        WallpaperLayer.Height = height;
        DesktopSizeLabel.Text = $"مساحة سطح المكتب: {width:0} × {height:0}";
    }

    private static Border CreateSizeBadge(double width, double height) => new()
    {
        Tag = "size-badge",
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Bottom,
        Margin = new Thickness(10, 0, 0, 10),
        Padding = new Thickness(8, 3, 8, 3),
        CornerRadius = new CornerRadius(8),
        Background = new SolidColorBrush(Color.FromArgb(190, 15, 23, 42)),
        IsHitTestVisible = false,
        Child = new TextBlock
        {
            Text = FormatSize(width, height),
            Foreground = Brushes.White,
            FontSize = 11,
            FontWeight = FontWeights.SemiBold
        }
    };

    private static string FormatSize(double width, double height) => $"{width:0} × {height:0}";

    private double CanvasWidth() =>
        LayoutCanvas.Width > 0 ? LayoutCanvas.Width : Math.Max(LayoutCanvas.ActualWidth, _vm?.LayoutSurfaceWidth ?? 1280);

    private double CanvasHeight() =>
        LayoutCanvas.Height > 0 ? LayoutCanvas.Height : Math.Max(LayoutCanvas.ActualHeight, _vm?.LayoutSurfaceHeight ?? 720);

    private void MoveHandles(double x, double y, double width, double height)
    {
        foreach (var handle in LayoutCanvas.Children.OfType<FrameworkElement>().Where(c => c.Tag is string tag && tag.Contains('|')))
        {
            var corner = ((string)handle.Tag).Split('|')[1];
            var left = corner is "nw" or "sw" ? x - 5 : x + width - 5;
            var top = corner is "nw" or "ne" ? y - 5 : y + height - 5;
            Canvas.SetLeft(handle, left);
            Canvas.SetTop(handle, top);
        }
    }

    private static bool IsFromButton(object? source)
    {
        var current = source as DependencyObject;
        while (current is not null)
        {
            if (current is Button)
                return true;
            current = VisualTreeHelper.GetParent(current);
        }
        return false;
    }

    private static void AnimateTile(FrameworkElement tile)
    {
        tile.BeginAnimation(OpacityProperty, new DoubleAnimation(0.88, 1, TimeSpan.FromMilliseconds(160)));
    }

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject parent) where T : DependencyObject
    {
        if (parent is null)
            yield break;
        var count = VisualTreeHelper.GetChildrenCount(parent);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match)
                yield return match;
            foreach (var nested in FindVisualChildren<T>(child))
                yield return nested;
        }
    }
}
