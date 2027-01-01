using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using AlMuhasib.UI.Models.InvoiceDesign;
using AlMuhasib.UI.Services.InvoiceDesign;
using AlMuhasib.UI.ViewModels.InvoiceDesign;

namespace AlMuhasib.UI.Controls.InvoiceDesign;

public partial class DesignCanvasControl : UserControl
{
    private readonly Dictionary<string, FrameworkElement> _visuals = new();
    private readonly List<Line> _guideLines = [];
    private DesignElementViewModel? _dragElement;
    private Point _dragStart;
    private Point _elementStart;
    private bool _isMoving;
    private ResizeHandle? _activeHandle;
    private Size _resizeStartSize;
    private Point _resizeStartPos;
    private bool _suppressSync;

    public DesignCanvasControl()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            RefreshPage();
            RebuildAll();
            Focus();
        };
    }

    public static readonly DependencyProperty ElementsProperty =
        DependencyProperty.Register(nameof(Elements), typeof(ObservableCollection<DesignElementViewModel>),
            typeof(DesignCanvasControl), new PropertyMetadata(null, OnElementsChanged));

    public static readonly DependencyProperty SelectedElementProperty =
        DependencyProperty.Register(nameof(SelectedElement), typeof(DesignElementViewModel),
            typeof(DesignCanvasControl), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnSelectedChanged));

    public static readonly DependencyProperty ZoomProperty =
        DependencyProperty.Register(nameof(Zoom), typeof(double), typeof(DesignCanvasControl),
            new PropertyMetadata(1.0, (_, __) => { /* handled via callback below */ }));

    public static readonly DependencyProperty PageWidthProperty =
        DependencyProperty.Register(nameof(PageWidth), typeof(double), typeof(DesignCanvasControl),
            new PropertyMetadata(PaperMetrics.A4Width, OnPageChanged));

    public static readonly DependencyProperty PageHeightProperty =
        DependencyProperty.Register(nameof(PageHeight), typeof(double), typeof(DesignCanvasControl),
            new PropertyMetadata(PaperMetrics.A4Height, OnPageChanged));

    public static readonly DependencyProperty PageBackgroundProperty =
        DependencyProperty.Register(nameof(PageBackground), typeof(string), typeof(DesignCanvasControl),
            new PropertyMetadata("#FFFFFF", OnPageChanged));

    public static readonly DependencyProperty WorkspaceBackgroundProperty =
        DependencyProperty.Register(nameof(WorkspaceBackground), typeof(string), typeof(DesignCanvasControl),
            new PropertyMetadata("#2B2F36", OnPageChanged));

    public static readonly DependencyProperty ShowGridProperty =
        DependencyProperty.Register(nameof(ShowGrid), typeof(bool), typeof(DesignCanvasControl),
            new PropertyMetadata(true, OnPageChanged));

    public static readonly DependencyProperty SnapEnabledProperty =
        DependencyProperty.Register(nameof(SnapEnabled), typeof(bool), typeof(DesignCanvasControl),
            new PropertyMetadata(true));

    public static readonly DependencyProperty ShowAlignmentGuidesProperty =
        DependencyProperty.Register(nameof(ShowAlignmentGuides), typeof(bool), typeof(DesignCanvasControl),
            new PropertyMetadata(true));

    public static readonly DependencyProperty ShowPrintMarginsProperty =
        DependencyProperty.Register(nameof(ShowPrintMargins), typeof(bool), typeof(DesignCanvasControl),
            new PropertyMetadata(true, OnPageChanged));

    public static readonly DependencyProperty MarginLeftProperty =
        DependencyProperty.Register(nameof(MarginLeft), typeof(double), typeof(DesignCanvasControl), new PropertyMetadata(28.0, OnPageChanged));
    public static readonly DependencyProperty MarginTopProperty =
        DependencyProperty.Register(nameof(MarginTop), typeof(double), typeof(DesignCanvasControl), new PropertyMetadata(28.0, OnPageChanged));
    public static readonly DependencyProperty MarginRightProperty =
        DependencyProperty.Register(nameof(MarginRight), typeof(double), typeof(DesignCanvasControl), new PropertyMetadata(28.0, OnPageChanged));
    public static readonly DependencyProperty MarginBottomProperty =
        DependencyProperty.Register(nameof(MarginBottom), typeof(double), typeof(DesignCanvasControl), new PropertyMetadata(28.0, OnPageChanged));

    public static readonly DependencyProperty DesignerProperty =
        DependencyProperty.Register(nameof(Designer), typeof(InvoiceTemplateDesignerViewModel), typeof(DesignCanvasControl));

    public ObservableCollection<DesignElementViewModel>? Elements
    {
        get => (ObservableCollection<DesignElementViewModel>?)GetValue(ElementsProperty);
        set => SetValue(ElementsProperty, value);
    }

    public DesignElementViewModel? SelectedElement
    {
        get => (DesignElementViewModel?)GetValue(SelectedElementProperty);
        set => SetValue(SelectedElementProperty, value);
    }

    public double Zoom
    {
        get => (double)GetValue(ZoomProperty);
        set => SetValue(ZoomProperty, value);
    }

    public double PageWidth { get => (double)GetValue(PageWidthProperty); set => SetValue(PageWidthProperty, value); }
    public double PageHeight { get => (double)GetValue(PageHeightProperty); set => SetValue(PageHeightProperty, value); }
    public string PageBackground { get => (string)GetValue(PageBackgroundProperty); set => SetValue(PageBackgroundProperty, value); }
    public string WorkspaceBackground { get => (string)GetValue(WorkspaceBackgroundProperty); set => SetValue(WorkspaceBackgroundProperty, value); }
    public bool ShowGrid { get => (bool)GetValue(ShowGridProperty); set => SetValue(ShowGridProperty, value); }
    public bool SnapEnabled { get => (bool)GetValue(SnapEnabledProperty); set => SetValue(SnapEnabledProperty, value); }
    public bool ShowAlignmentGuides { get => (bool)GetValue(ShowAlignmentGuidesProperty); set => SetValue(ShowAlignmentGuidesProperty, value); }
    public bool ShowPrintMargins { get => (bool)GetValue(ShowPrintMarginsProperty); set => SetValue(ShowPrintMarginsProperty, value); }
    public double MarginLeft { get => (double)GetValue(MarginLeftProperty); set => SetValue(MarginLeftProperty, value); }
    public double MarginTop { get => (double)GetValue(MarginTopProperty); set => SetValue(MarginTopProperty, value); }
    public double MarginRight { get => (double)GetValue(MarginRightProperty); set => SetValue(MarginRightProperty, value); }
    public double MarginBottom { get => (double)GetValue(MarginBottomProperty); set => SetValue(MarginBottomProperty, value); }
    public InvoiceTemplateDesignerViewModel? Designer
    {
        get => (InvoiceTemplateDesignerViewModel?)GetValue(DesignerProperty);
        set => SetValue(DesignerProperty, value);
    }

    public FrameworkElement PaperVisual => PaperBorder;

    private static void OnElementsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var ctrl = (DesignCanvasControl)d;
        if (e.OldValue is ObservableCollection<DesignElementViewModel> oldCol)
            oldCol.CollectionChanged -= ctrl.OnElementsCollectionChanged;
        if (e.NewValue is ObservableCollection<DesignElementViewModel> newCol)
            newCol.CollectionChanged += ctrl.OnElementsCollectionChanged;
        ctrl.RebuildAll();
    }

    private static void OnSelectedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var ctrl = (DesignCanvasControl)d;
        ctrl.UpdateSelectionChrome();
    }

    private static void OnPageChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((DesignCanvasControl)d).RefreshPage();
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == ZoomProperty)
            ApplyZoom();
    }

    private void OnElementsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            RebuildAll();
            return;
        }

        if (e.OldItems is not null)
        {
            foreach (DesignElementViewModel vm in e.OldItems)
            {
                vm.Changed -= OnElementVmChanged;
                if (_visuals.Remove(vm.Id, out var visual))
                    ElementsLayer.Children.Remove(visual);
            }
        }

        if (e.NewItems is not null)
        {
            foreach (DesignElementViewModel vm in e.NewItems)
            {
                vm.Changed += OnElementVmChanged;
                AddVisual(vm);
            }
        }

        UpdateSelectionChrome();
    }

    private void RebuildAll()
    {
        ElementsLayer.Children.Clear();
        _visuals.Clear();
        if (Elements is null) return;

        foreach (var vm in Elements.OrderBy(x => x.ZIndex))
        {
            vm.Changed -= OnElementVmChanged;
            vm.Changed += OnElementVmChanged;
            AddVisual(vm);
        }
        UpdateSelectionChrome();
    }

    private void OnElementVmChanged(object? sender, EventArgs e)
    {
        if (_suppressSync || sender is not DesignElementViewModel vm) return;
        if (_visuals.TryGetValue(vm.Id, out var visual))
            RefreshVisual(visual, vm);
        else
            AddVisual(vm);
        if (ReferenceEquals(SelectedElement, vm))
            UpdateSelectionChrome();
    }

    private void RefreshPage()
    {
        PaperBorder.Width = PageWidth;
        PaperBorder.Height = PageHeight;
        PaperBorder.Background = BrushFrom(PageBackground, Brushes.White);
        Background = BrushFrom(WorkspaceBackground, new SolidColorBrush(Color.FromRgb(0x2B, 0x2F, 0x36)));
        Scroller.Background = Background;
        DrawGrid();
        DrawMargins();
        ApplyZoom();
    }

    private void ApplyZoom()
    {
        WorkspaceRoot.LayoutTransform = new ScaleTransform(Zoom, Zoom);
    }

    private void DrawGrid()
    {
        GridLayer.Children.Clear();
        if (!ShowGrid) return;

        const double step = 10;
        var brush = new SolidColorBrush(Color.FromArgb(40, 21, 101, 192));
        for (double x = 0; x <= PageWidth; x += step)
        {
            GridLayer.Children.Add(new Line
            {
                X1 = x, Y1 = 0, X2 = x, Y2 = PageHeight,
                Stroke = brush, StrokeThickness = 0.5
            });
        }
        for (double y = 0; y <= PageHeight; y += step)
        {
            GridLayer.Children.Add(new Line
            {
                X1 = 0, Y1 = y, X2 = PageWidth, Y2 = y,
                Stroke = brush, StrokeThickness = 0.5
            });
        }
    }

    private void DrawMargins()
    {
        MarginLayer.Children.Clear();
        if (!ShowPrintMargins) return;

        var rect = new System.Windows.Shapes.Rectangle
        {
            Width = Math.Max(0, PageWidth - MarginLeft - MarginRight),
            Height = Math.Max(0, PageHeight - MarginTop - MarginBottom),
            Stroke = new SolidColorBrush(Color.FromArgb(90, 244, 67, 54)),
            StrokeThickness = 1,
            StrokeDashArray = new DoubleCollection { 4, 3 },
            Fill = Brushes.Transparent
        };
        Canvas.SetLeft(rect, MarginLeft);
        Canvas.SetTop(rect, MarginTop);
        MarginLayer.Children.Add(rect);
    }

    private void AddVisual(DesignElementViewModel vm)
    {
        var host = CreateHost(vm);
        _visuals[vm.Id] = host;
        ElementsLayer.Children.Add(host);
        RefreshVisual(host, vm);
    }

    private Border CreateHost(DesignElementViewModel vm)
    {
        var host = new Border
        {
            Tag = vm,
            Cursor = Cursors.SizeAll,
            SnapsToDevicePixels = true
        };
        host.MouseLeftButtonDown += OnElementMouseDown;
        host.MouseMove += OnElementMouseMove;
        host.MouseLeftButtonUp += OnElementMouseUp;
        return host;
    }

    private void RefreshVisual(FrameworkElement host, DesignElementViewModel vm)
    {
        if (host is not Border border) return;

        border.Width = vm.Width;
        border.Height = vm.Height;
        border.Opacity = vm.Opacity;
        border.RenderTransformOrigin = new Point(0.5, 0.5);
        border.RenderTransform = new RotateTransform(vm.Rotation);
        Canvas.SetLeft(border, vm.X);
        Canvas.SetTop(border, vm.Y);
        Panel.SetZIndex(border, vm.ZIndex);

        border.Child = BuildContent(vm);
        border.Background = Brushes.Transparent;
    }

    private UIElement BuildContent(DesignElementViewModel vm)
    {
        switch (vm.Type)
        {
            case DesignElementType.ItemsTable:
                return BuildTable(vm);
            case DesignElementType.Line:
            case DesignElementType.Separator:
                return new Border
                {
                    Background = BrushFrom(vm.Type == DesignElementType.Line ? vm.StrokeColor : vm.FillColor, Brushes.Gray),
                    CornerRadius = new CornerRadius(vm.Type == DesignElementType.Separator ? 2 : 0)
                };
            case DesignElementType.Rectangle:
            case DesignElementType.Frame:
            {
                if (!string.IsNullOrWhiteSpace(vm.Model.StrokeDashArray))
                    return BuildDashedFrame(vm);

                var shape = new Border
                {
                    Background = BrushFrom(vm.FillColor, Brushes.Transparent),
                    BorderBrush = BrushFrom(vm.StrokeColor, Brushes.SteelBlue),
                    BorderThickness = new Thickness(vm.StrokeThickness),
                    CornerRadius = new CornerRadius(vm.CornerRadius),
                    Padding = new Thickness(vm.Padding)
                };
                if (!string.IsNullOrWhiteSpace(vm.Text))
                {
                    var frameText = new TextBlock
                    {
                        Text = DummyInvoicePreviewData.Resolve(vm.FieldKey, vm.Text),
                        FontFamily = new FontFamily(vm.FontFamily),
                        FontSize = Math.Max(10, vm.FontSize),
                        FontWeight = vm.IsBold ? FontWeights.Bold : FontWeights.Normal,
                        Foreground = BrushFrom(vm.Foreground, Brushes.Black),
                        TextWrapping = TextWrapping.Wrap,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    DesignTextLayout.Apply(frameText, vm.TextAlignment, vm.FlowDirection);
                    shape.Child = frameText;
                }
                return shape;
            }
            case DesignElementType.Ellipse:
                return new Ellipse
                {
                    Fill = BrushFrom(vm.FillColor, Brushes.Transparent),
                    Stroke = BrushFrom(vm.StrokeColor, Brushes.SteelBlue),
                    StrokeThickness = vm.StrokeThickness
                };
            case DesignElementType.Image:
                return BuildImage(vm);
            case DesignElementType.QrCode:
            case DesignElementType.Barcode:
                return new Border
                {
                    Background = Brushes.White,
                    BorderBrush = Brushes.Gray,
                    BorderThickness = new Thickness(1),
                    Child = new TextBlock
                    {
                        Text = vm.Type == DesignElementType.QrCode ? $"QR\n{vm.Text}" : $"||||| {vm.Text}",
                        FontSize = 10,
                        TextAlignment = TextAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Foreground = Brushes.DimGray
                    }
                };
            default:
                return BuildText(vm);
        }
    }

    private static Border BuildText(DesignElementViewModel vm)
    {
        var display = DummyInvoicePreviewData.Resolve(vm.FieldKey, vm.Text);
        return new Border
        {
            Background = BrushFrom(vm.Background, Brushes.Transparent),
            BorderBrush = BrushFrom(vm.BorderColor, Brushes.Transparent),
            BorderThickness = new Thickness(vm.BorderThickness),
            CornerRadius = new CornerRadius(vm.CornerRadius),
            Padding = new Thickness(vm.Padding),
            Child = CreateTextBlock(
                display,
                vm.FontFamily,
                vm.FontSize,
                vm.IsBold,
                vm.IsItalic,
                vm.Foreground,
                vm.TextAlignment,
                vm.FlowDirection,
                vm.Type == DesignElementType.MultilineText)
        };
    }

    private static UIElement BuildImage(DesignElementViewModel vm)
    {
        if (!string.IsNullOrWhiteSpace(vm.ImageData) && TryLoadImage(vm.ImageData, out var bmp))
        {
            return new Border
            {
                BorderBrush = BrushFrom(vm.BorderColor, Brushes.Transparent),
                BorderThickness = new Thickness(vm.BorderThickness),
                Background = BrushFrom(vm.Background, Brushes.Transparent),
                Child = new Image
                {
                    Source = bmp,
                    Stretch = vm.ImageStretch switch
                    {
                        ImageStretchKind.Fill => Stretch.Fill,
                        ImageStretchKind.UniformToFill => Stretch.UniformToFill,
                        ImageStretchKind.None => Stretch.None,
                        _ => Stretch.Uniform
                    }
                }
            };
        }

        return new Border
        {
            Background = BrushFrom(vm.Background, new SolidColorBrush(Color.FromRgb(0xFA, 0xFA, 0xFA))),
            BorderBrush = BrushFrom(vm.BorderColor, Brushes.Silver),
            BorderThickness = new Thickness(Math.Max(1, vm.BorderThickness)),
            Child = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Children =
                {
                    new TextBlock
                    {
                        Text = "🖼",
                        FontSize = 22,
                        HorizontalAlignment = HorizontalAlignment.Center
                    },
                    new TextBlock
                    {
                        Text = vm.Name,
                        FontSize = 11,
                        Foreground = Brushes.Gray,
                        HorizontalAlignment = HorizontalAlignment.Center
                    }
                }
            }
        };
    }

    private static FrameworkElement BuildTable(DesignElementViewModel vm)
    {
        var grid = new Grid { FlowDirection = FlowDirection.LeftToRight };
        var columns = DesignTextLayout.VisualColumns(vm.Model.Columns);

        foreach (var col in columns)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(20, col.Width), GridUnitType.Star) });

        var rows = DummyInvoicePreviewData.Lines;
        var rowCount = (vm.ShowTableHeader ? 1 : 0) + rows.Count;
        for (var r = 0; r < rowCount; r++)
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var rowIndex = 0;
        if (vm.ShowTableHeader)
        {
            for (var c = 0; c < columns.Count; c++)
            {
                var cell = new Border
                {
                    Background = BrushFrom(vm.HeaderBackground, Brushes.SteelBlue),
                    Padding = new Thickness(4),
                    BorderBrush = BrushFrom(vm.TableBorderColor, Brushes.LightSteelBlue),
                    BorderThickness = TableCellBorder(vm, c == columns.Count - 1),
                    Child = new TextBlock
                    {
                        Text = columns[c].Header,
                        FontSize = vm.HeaderFontSize,
                        FontWeight = FontWeights.Bold,
                        Foreground = BrushFrom(vm.HeaderForeground, Brushes.White),
                        TextAlignment = TextAlignment.Center,
                        HorizontalAlignment = HorizontalAlignment.Center
                    }
                };
                Grid.SetRow(cell, 0);
                Grid.SetColumn(cell, c);
                grid.Children.Add(cell);
            }
            rowIndex = 1;
        }

        for (var r = 0; r < rows.Count; r++)
        {
            var line = rows[r];
            var bg = r % 2 == 0
                ? BrushFrom(vm.RowBackground, Brushes.White)
                : BrushFrom(vm.AlternatingRowBackground, new SolidColorBrush(Color.FromRgb(0xE3, 0xF2, 0xFD)));

            for (var c = 0; c < columns.Count; c++)
            {
                var text = InvoiceTableFields.CellText(
                    columns[c].FieldKey,
                    InvoiceTableFields.FromDummy(line, r));
                var cell = new Border
                {
                    Background = bg,
                    Padding = new Thickness(3),
                    BorderBrush = BrushFrom(vm.TableBorderColor, Brushes.LightSteelBlue),
                    BorderThickness = TableCellBorder(vm, c == columns.Count - 1),
                    Child = new TextBlock
                    {
                        Text = text,
                        FontSize = vm.CellFontSize,
                        Foreground = BrushFrom(vm.CellForeground, Brushes.Black),
                        TextAlignment = TextAlignment.Center,
                        HorizontalAlignment = HorizontalAlignment.Center
                    }
                };
                Grid.SetRow(cell, rowIndex + r);
                Grid.SetColumn(cell, c);
                grid.Children.Add(cell);
            }
        }

        return new Border
        {
            Background = BrushFrom(vm.RowBackground, Brushes.White),
            BorderBrush = BrushFrom(vm.TableBorderColor, Brushes.LightSteelBlue),
            BorderThickness = new Thickness(vm.TableBorderThickness),
            Child = grid
        };
    }

    private static Thickness TableCellBorder(DesignElementViewModel vm, bool isLast) =>
        vm.ShowVerticalGrid
            ? (isLast
                ? new Thickness(0, 0, 0, vm.TableBorderThickness)
                : new Thickness(0, 0, vm.TableBorderThickness, vm.TableBorderThickness))
            : new Thickness(0, 0, 0, vm.TableBorderThickness);

    private static UIElement BuildDashedFrame(DesignElementViewModel vm)
    {
        var grid = new Grid();
        var rect = new System.Windows.Shapes.Rectangle
        {
            Stroke = BrushFrom(vm.StrokeColor, Brushes.SteelBlue),
            StrokeThickness = Math.Max(1, vm.StrokeThickness),
            Fill = BrushFrom(vm.FillColor, Brushes.Transparent),
            RadiusX = vm.CornerRadius,
            RadiusY = vm.CornerRadius,
            StrokeDashArray = ParseDashArray(vm.Model.StrokeDashArray)
        };
        grid.Children.Add(rect);
        if (!string.IsNullOrWhiteSpace(vm.Text))
        {
            var frameLabel = new TextBlock
            {
                Text = DummyInvoicePreviewData.Resolve(vm.FieldKey, vm.Text),
                FontSize = Math.Max(10, vm.FontSize),
                FontWeight = vm.IsBold ? FontWeights.Bold : FontWeights.Normal,
                Foreground = BrushFrom(vm.Foreground, Brushes.Black),
                VerticalAlignment = VerticalAlignment.Center
            };
            DesignTextLayout.Apply(frameLabel, DesignTextAlignment.Center, vm.FlowDirection);
            grid.Children.Add(frameLabel);
        }
        return grid;
    }

    private static DoubleCollection ParseDashArray(string? value)
    {
        var dashes = new DoubleCollection();
        if (string.IsNullOrWhiteSpace(value))
            return dashes;
        foreach (var part in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (double.TryParse(part, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var n))
                dashes.Add(n);
        }
        return dashes.Count == 0 ? new DoubleCollection { 5, 3 } : dashes;
    }

    private void OnElementMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.Tag is not DesignElementViewModel vm)
            return;

        Focus();
        Designer?.SelectElementCommand.Execute(vm);
        SelectedElement = vm;

        if (vm.IsLocked) return;

        _dragElement = vm;
        _dragStart = e.GetPosition(ElementsLayer);
        _elementStart = new Point(vm.X, vm.Y);
        _isMoving = true;
        fe.CaptureMouse();
        e.Handled = true;
    }

    private void OnElementMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isMoving || _dragElement is null || e.LeftButton != MouseButtonState.Pressed)
            return;

        var pos = e.GetPosition(ElementsLayer);
        var dx = pos.X - _dragStart.X;
        var dy = pos.Y - _dragStart.Y;
        var x = _elementStart.X + dx;
        var y = _elementStart.Y + dy;

        if (SnapEnabled)
        {
            x = Math.Round(x / 10.0) * 10;
            y = Math.Round(y / 10.0) * 10;
        }

        x = Math.Clamp(x, 0, Math.Max(0, PageWidth - _dragElement.Width));
        y = Math.Clamp(y, 0, Math.Max(0, PageHeight - _dragElement.Height));

        if (ShowAlignmentGuides)
            ApplyGuides(_dragElement, ref x, ref y);

        _suppressSync = true;
        _dragElement.X = x;
        _dragElement.Y = y;
        _suppressSync = false;

        if (_visuals.TryGetValue(_dragElement.Id, out var visual))
        {
            Canvas.SetLeft(visual, x);
            Canvas.SetTop(visual, y);
        }
        UpdateSelectionChrome();
    }

    private void OnElementMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe)
            fe.ReleaseMouseCapture();

        if (_isMoving && _dragElement is not null)
            Designer?.NotifyElementsMoved();

        _isMoving = false;
        _dragElement = null;
        ClearGuides();
    }

    private void ApplyGuides(DesignElementViewModel moving, ref double x, ref double y)
    {
        ClearGuides();
        if (Elements is null) return;

        const double threshold = 4;
        var others = Elements.Where(e => e.Id != moving.Id).ToList();
        foreach (var other in others)
        {
            MaybeGuide(ref x, other.X, moving.Y, moving.Height, other.Y, other.Height, true, threshold);
            MaybeGuide(ref x, other.X + other.Width / 2 - moving.Width / 2, moving.Y, moving.Height, other.Y, other.Height, true, threshold);
            MaybeGuide(ref x, other.X + other.Width - moving.Width, moving.Y, moving.Height, other.Y, other.Height, true, threshold);

            MaybeGuide(ref y, other.Y, moving.X, moving.Width, other.X, other.Width, false, threshold);
            MaybeGuide(ref y, other.Y + other.Height / 2 - moving.Height / 2, moving.X, moving.Width, other.X, other.Width, false, threshold);
            MaybeGuide(ref y, other.Y + other.Height - moving.Height, moving.X, moving.Width, other.X, other.Width, false, threshold);
        }
    }

    private void MaybeGuide(ref double value, double target, double a, double aSize, double b, double bSize, bool vertical, double threshold)
    {
        if (Math.Abs(value - target) > threshold)
            return;

        value = target;
        var line = new Line
        {
            Stroke = new SolidColorBrush(Color.FromRgb(0x00, 0x96, 0x88)),
            StrokeThickness = 1,
            StrokeDashArray = new DoubleCollection { 3, 2 }
        };

        if (vertical)
        {
            // Shared X guide between moving and other element.
            line.X1 = line.X2 = value;
            line.Y1 = Math.Min(a, b);
            line.Y2 = Math.Max(a + aSize, b + bSize);
        }
        else
        {
            // Shared Y guide.
            line.Y1 = line.Y2 = value;
            line.X1 = Math.Min(a, b);
            line.X2 = Math.Max(a + aSize, b + bSize);
        }

        GuidesLayer.Children.Add(line);
        _guideLines.Add(line);
    }

    private void ClearGuides()
    {
        GuidesLayer.Children.Clear();
        _guideLines.Clear();
    }

    private void UpdateSelectionChrome()
    {
        SelectionLayer.Children.Clear();
        if (SelectedElement is null || !_visuals.ContainsKey(SelectedElement.Id))
            return;

        var el = SelectedElement;
        var frame = new System.Windows.Shapes.Rectangle
        {
            Width = el.Width,
            Height = el.Height,
            Stroke = new SolidColorBrush(Color.FromRgb(0x15, 0x65, 0xC0)),
            StrokeThickness = 1.5,
            Fill = Brushes.Transparent,
            IsHitTestVisible = false
        };
        Canvas.SetLeft(frame, el.X);
        Canvas.SetTop(frame, el.Y);
        SelectionLayer.Children.Add(frame);

        foreach (ResizeHandle handle in Enum.GetValues<ResizeHandle>())
        {
            var thumb = CreateHandle(el, handle);
            SelectionLayer.Children.Add(thumb);
        }
    }

    private Thumb CreateHandle(DesignElementViewModel el, ResizeHandle handle)
    {
        const double size = 8;
        var thumb = new Thumb
        {
            Width = size,
            Height = size,
            Tag = handle,
            Cursor = CursorFor(handle),
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x15, 0x65, 0xC0)),
            BorderThickness = new Thickness(1.5),
            Template = CreateThumbTemplate()
        };

        var (hx, hy) = HandlePoint(el, handle);
        Canvas.SetLeft(thumb, hx - size / 2);
        Canvas.SetTop(thumb, hy - size / 2);

        thumb.DragStarted += (_, _) =>
        {
            _activeHandle = handle;
            _resizeStartSize = new Size(el.Width, el.Height);
            _resizeStartPos = new Point(el.X, el.Y);
        };
        thumb.DragDelta += (_, e) => OnResizeDelta(el, handle, e.HorizontalChange, e.VerticalChange);
        thumb.DragCompleted += (_, _) =>
        {
            _activeHandle = null;
            Designer?.NotifyElementsMoved();
        };

        return thumb;
    }

    private void OnResizeDelta(DesignElementViewModel el, ResizeHandle handle, double dx, double dy)
    {
        if (el.IsLocked) return;

        var x = _resizeStartPos.X;
        var y = _resizeStartPos.Y;
        var w = _resizeStartSize.Width;
        var h = _resizeStartSize.Height;

        // Accumulate via current thumb position by updating start each time is messy;
        // use absolute from start + total delta stored on thumb Tag pair — simplify with current values:
        switch (handle)
        {
            case ResizeHandle.E:
                w = Math.Max(8, _resizeStartSize.Width + dx);
                break;
            case ResizeHandle.W:
                w = Math.Max(8, _resizeStartSize.Width - dx);
                x = _resizeStartPos.X + dx;
                if (w == 8) x = _resizeStartPos.X + _resizeStartSize.Width - 8;
                break;
            case ResizeHandle.S:
                h = Math.Max(8, _resizeStartSize.Height + dy);
                break;
            case ResizeHandle.N:
                h = Math.Max(8, _resizeStartSize.Height - dy);
                y = _resizeStartPos.Y + dy;
                if (h == 8) y = _resizeStartPos.Y + _resizeStartSize.Height - 8;
                break;
            case ResizeHandle.SE:
                w = Math.Max(8, _resizeStartSize.Width + dx);
                h = Math.Max(8, _resizeStartSize.Height + dy);
                break;
            case ResizeHandle.NE:
                w = Math.Max(8, _resizeStartSize.Width + dx);
                h = Math.Max(8, _resizeStartSize.Height - dy);
                y = _resizeStartPos.Y + dy;
                break;
            case ResizeHandle.SW:
                w = Math.Max(8, _resizeStartSize.Width - dx);
                h = Math.Max(8, _resizeStartSize.Height + dy);
                x = _resizeStartPos.X + dx;
                break;
            case ResizeHandle.NW:
                w = Math.Max(8, _resizeStartSize.Width - dx);
                h = Math.Max(8, _resizeStartSize.Height - dy);
                x = _resizeStartPos.X + dx;
                y = _resizeStartPos.Y + dy;
                break;
        }

        // Fix continuous resize: update start baselines from cumulative pointer — use live model deltas instead
        // Recompute from current mouse relative approach:
        // Actually DragDelta gives incremental changes. Accumulate into start:
        _resizeStartSize = new Size(w, h);
        _resizeStartPos = new Point(x, y);

        if (SnapEnabled)
        {
            w = Math.Max(8, Math.Round(w / 10.0) * 10);
            h = Math.Max(8, Math.Round(h / 10.0) * 10);
            x = Math.Round(x / 10.0) * 10;
            y = Math.Round(y / 10.0) * 10;
        }

        _suppressSync = true;
        el.X = Math.Clamp(x, 0, PageWidth);
        el.Y = Math.Clamp(y, 0, PageHeight);
        el.Width = Math.Min(w, PageWidth - el.X);
        el.Height = Math.Min(h, PageHeight - el.Y);
        _suppressSync = false;

        if (_visuals.TryGetValue(el.Id, out var visual))
            RefreshVisual(visual, el);
        UpdateSelectionChrome();
    }

    private static ControlTemplate CreateThumbTemplate()
    {
        var template = new ControlTemplate(typeof(Thumb));
        var factory = new FrameworkElementFactory(typeof(Ellipse));
        factory.SetValue(Shape.FillProperty, Brushes.White);
        factory.SetValue(Shape.StrokeProperty, new SolidColorBrush(Color.FromRgb(0x15, 0x65, 0xC0)));
        factory.SetValue(Shape.StrokeThicknessProperty, 1.5);
        template.VisualTree = factory;
        return template;
    }

    private static (double X, double Y) HandlePoint(DesignElementViewModel el, ResizeHandle handle) => handle switch
    {
        ResizeHandle.NW => (el.X, el.Y),
        ResizeHandle.N => (el.X + el.Width / 2, el.Y),
        ResizeHandle.NE => (el.X + el.Width, el.Y),
        ResizeHandle.E => (el.X + el.Width, el.Y + el.Height / 2),
        ResizeHandle.SE => (el.X + el.Width, el.Y + el.Height),
        ResizeHandle.S => (el.X + el.Width / 2, el.Y + el.Height),
        ResizeHandle.SW => (el.X, el.Y + el.Height),
        ResizeHandle.W => (el.X, el.Y + el.Height / 2),
        _ => (el.X, el.Y)
    };

    private static Cursor CursorFor(ResizeHandle handle) => handle switch
    {
        ResizeHandle.N or ResizeHandle.S => Cursors.SizeNS,
        ResizeHandle.E or ResizeHandle.W => Cursors.SizeWE,
        ResizeHandle.NE or ResizeHandle.SW => Cursors.SizeNESW,
        _ => Cursors.SizeNWSE
    };

    private void OnPaperMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource == PaperRoot || e.OriginalSource == GridLayer || e.OriginalSource == ElementsLayer)
        {
            Designer?.ClearSelectionCommand.Execute(null);
            SelectedElement = null;
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (e.OriginalSource is DependencyObject d)
        {
            var inElement = false;
            while (d is not null)
            {
                if (d is FrameworkElement fe && fe.Tag is DesignElementViewModel)
                {
                    inElement = true;
                    break;
                }
                if (d is Thumb) { inElement = true; break; }
                d = VisualTreeHelper.GetParent(d);
            }
            if (!inElement)
            {
                Designer?.ClearSelectionCommand.Execute(null);
                SelectedElement = null;
            }
        }
        Focus();
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.StringFormat) || e.Data.GetDataPresent(typeof(ElementLibraryItem)))
        {
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
        }
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        ElementLibraryItem? item = null;
        if (e.Data.GetDataPresent(typeof(ElementLibraryItem)))
            item = e.Data.GetData(typeof(ElementLibraryItem)) as ElementLibraryItem;
        else if (e.Data.GetDataPresent(DataFormats.StringFormat))
        {
            var payload = e.Data.GetData(DataFormats.StringFormat) as string;
            item = ParsePayload(payload);
        }

        if (item is null || Designer is null) return;

        var pos = e.GetPosition(ElementsLayer);
        var x = Math.Clamp(pos.X, 0, PageWidth - 40);
        var y = Math.Clamp(pos.Y, 0, PageHeight - 20);
        if (SnapEnabled)
        {
            x = Math.Round(x / 10.0) * 10;
            y = Math.Round(y / 10.0) * 10;
        }

        Designer.AddElementFromLibrary(item, x, y);
        e.Handled = true;
    }

    private static ElementLibraryItem? ParsePayload(string? payload)
    {
        if (string.IsNullOrWhiteSpace(payload)) return null;
        var parts = payload.Split('|');
        if (parts.Length < 1) return null;
        if (!Enum.TryParse<DesignElementType>(parts[0], out var type)) return null;
        return new ElementLibraryItem
        {
            Title = type.ToString(),
            ElementType = type,
            FieldKey = parts.Length > 1 && parts[1].Length > 0 ? parts[1] : null,
            DefaultText = parts.Length > 2 ? parts[2] : null,
            Icon = MaterialDesignThemes.Wpf.PackIconKind.Shape
        };
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (SelectedElement is null) return;
        var step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1;
        switch (e.Key)
        {
            case Key.Delete:
                Designer?.DeleteSelectedCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Left:
                SelectedElement.X = Math.Max(0, SelectedElement.X - step);
                Designer?.NotifyElementsMoved();
                e.Handled = true;
                break;
            case Key.Right:
                SelectedElement.X += step;
                Designer?.NotifyElementsMoved();
                e.Handled = true;
                break;
            case Key.Up:
                SelectedElement.Y = Math.Max(0, SelectedElement.Y - step);
                Designer?.NotifyElementsMoved();
                e.Handled = true;
                break;
            case Key.Down:
                SelectedElement.Y += step;
                Designer?.NotifyElementsMoved();
                e.Handled = true;
                break;
            case Key.C when Keyboard.Modifiers.HasFlag(ModifierKeys.Control):
                Designer?.DuplicateSelectedCommand.Execute(null);
                e.Handled = true;
                break;
        }
        UpdateSelectionChrome();
    }

    private void OnScrollerPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            var delta = e.Delta > 0 ? 0.1 : -0.1;
            Zoom = Math.Clamp(Math.Round(Zoom + delta, 2), 0.4, 2.5);
            e.Handled = true;
        }
    }

    private static bool TryLoadImage(string data, out BitmapImage bmp)
    {
        bmp = new BitmapImage();
        try
        {
            var payload = data.Contains(',') ? data[(data.IndexOf(',') + 1)..] : data;
            var bytes = Convert.FromBase64String(payload);
            using var ms = new MemoryStream(bytes);
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static TextBlock CreateTextBlock(
        string text,
        string fontFamily,
        double fontSize,
        bool bold,
        bool italic,
        string foreground,
        DesignTextAlignment align,
        DesignFlowDirection flow,
        bool wrap)
    {
        var block = new TextBlock
        {
            Text = text,
            FontFamily = new FontFamily(fontFamily),
            FontSize = fontSize,
            FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
            FontStyle = italic ? FontStyles.Italic : FontStyles.Normal,
            Foreground = BrushFrom(foreground, Brushes.Black),
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
            VerticalAlignment = VerticalAlignment.Center
        };
        DesignTextLayout.Apply(block, align, flow);
        return block;
    }

    private static Brush BrushFrom(string? hex, Brush fallback)
    {
        if (string.IsNullOrWhiteSpace(hex) || hex.Equals("Transparent", StringComparison.OrdinalIgnoreCase))
            return Brushes.Transparent;
        try
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)!);
        }
        catch
        {
            return fallback;
        }
    }

    private enum ResizeHandle { NW, N, NE, E, SE, S, SW, W }
}
