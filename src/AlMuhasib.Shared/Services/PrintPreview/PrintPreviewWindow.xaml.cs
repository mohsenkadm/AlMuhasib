using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;

namespace AlMuhasib.Shared.Services.PrintPreview;

public partial class PrintPreviewWindow : Window
{
    private const double MinZoom = 25;
    private const double MaxZoom = 400;
    private const double ZoomStep = 10;

    private readonly FlowDocument _document;
    private readonly string _jobName;
    private readonly Thickness _initialPadding;
    private readonly Size _initialPageSize;
    private double _zoomPercent = 100;
    private int _currentPage = 1;
    private int _pageCount = 1;
    private int _rebuildGeneration;
    private bool _suppressLayoutEvents;
    private bool _isFullscreen;
    private bool _isRebuilding;
    private bool _updatingPageFromScroll;
    private bool _printAllPages = true;
    private Thickness? _customMargins;
    private List<Border> _pageCards = [];
    private readonly List<DocumentPage> _documentPages = [];

    public PrintPreviewWindow(FlowDocument document, string jobName, int defaultCopies = 1)
    {
        InitializeComponent();

        _document = document;
        _jobName = jobName;
        _initialPadding = document.PagePadding;
        _initialPageSize = new Size(
            document.PageWidth > 0 ? document.PageWidth : 793.7,
            document.PageHeight > 0 ? document.PageHeight : 1122.5);

        JobTitleText.Text = string.IsNullOrWhiteSpace(jobName) ? "تقرير" : jobName;
        CopiesBox.Text = Math.Max(1, defaultCopies).ToString();

        _suppressLayoutEvents = true;
        PopulatePrinters();
        PopulatePaperSizes();
        PopulateOrientation();
        PopulateMargins();
        PopulateColorModes();
        SyncCustomMarginFields(_initialPadding);
        _suppressLayoutEvents = false;

        Loaded += OnLoaded;
        SizeChanged += OnWindowSizeChanged;
        Closed += (_, _) => ClearPageCards();
        PreviewScroll.ScrollChanged += OnPreviewScrollChanged;
        ApplyCenteredShellLayout();
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        // Borderless overlay window — no OS caption buttons.
    }

    private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!IsLoaded)
            return;

        if (!_isFullscreen)
            ApplyCenteredShellLayout();

        ScheduleFitToWidth();
    }

    private void OnPreviewScrollSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!IsLoaded || e.PreviousSize.Width <= 0)
            return;
        if (Math.Abs(e.NewSize.Width - e.PreviousSize.Width) < 1)
            return;
        ScheduleFitToWidth();
    }

    private void OnPagesViewportSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!IsLoaded || e.PreviousSize.Width <= 0)
            return;
        if (Math.Abs(e.NewSize.Width - e.PreviousSize.Width) < 1)
            return;
        ScheduleFitToWidth();
    }

    private void ScheduleFitToWidth()
    {
        Dispatcher.BeginInvoke(() =>
        {
            FitToWidth(animate: false);
            // LTR scroll: offset 0 keeps the left edge visible (no left clipping).
            PreviewScroll.ScrollToHorizontalOffset(0);
        }, DispatcherPriority.Loaded);
    }

    private void ScheduleRebuildPages(bool preserveZoom)
    {
        var generation = ++_rebuildGeneration;
        // ApplicationIdle: let ComboBox close first, then rebuild — avoids visual re-parent crashes
        // and keeps dropdown selection feeling responsive.
        Dispatcher.BeginInvoke(() =>
        {
            if (generation != _rebuildGeneration || _isRebuilding)
                return;
            RebuildPages(preserveZoom);
        }, DispatcherPriority.ApplicationIdle);
    }

    private void ApplyCenteredShellLayout()
    {
        if (ShellRoot is null)
            return;

        _isFullscreen = false;

        var availW = ActualWidth > 100 ? ActualWidth : SystemParameters.WorkArea.Width;
        var availH = ActualHeight > 100 ? ActualHeight : SystemParameters.WorkArea.Height;
        const double outerPad = 48;

        ShellRoot.Width = Math.Clamp(availW - outerPad, 680, 1180);
        ShellRoot.Height = Math.Clamp(availH - outerPad, 500, 820);
        ShellRoot.MaxWidth = 1180;
        ShellRoot.MaxHeight = 920;
        ShellRoot.HorizontalAlignment = HorizontalAlignment.Center;
        ShellRoot.VerticalAlignment = VerticalAlignment.Center;
        ShellRoot.Margin = new Thickness(16);
        ShellRoot.CornerRadius = new CornerRadius(20);
        ShellRoot.BorderThickness = new Thickness(1);

        if (SidePanelColumn is not null)
        {
            SidePanelColumn.Width = ShellRoot.Width switch
            {
                < 820 => new GridLength(290),
                < 980 => new GridLength(320),
                _ => new GridLength(340)
            };
        }

        if (FullscreenButton is not null)
        {
            FullscreenButton.Content = "\uE740";
            FullscreenButton.ToolTip = "ملء الشاشة";
        }
    }

    private void ApplyFullscreenShellLayout()
    {
        if (ShellRoot is null)
            return;

        _isFullscreen = true;
        ShellRoot.Width = double.NaN;
        ShellRoot.Height = double.NaN;
        ShellRoot.MaxWidth = double.PositiveInfinity;
        ShellRoot.MaxHeight = double.PositiveInfinity;
        ShellRoot.HorizontalAlignment = HorizontalAlignment.Stretch;
        ShellRoot.VerticalAlignment = VerticalAlignment.Stretch;
        ShellRoot.Margin = new Thickness(0);
        ShellRoot.CornerRadius = new CornerRadius(0);
        ShellRoot.BorderThickness = new Thickness(0);

        if (SidePanelColumn is not null)
            SidePanelColumn.Width = new GridLength(340);

        if (FullscreenButton is not null)
        {
            FullscreenButton.Content = "\uE73F";
            FullscreenButton.ToolTip = "تصغير النافذة";
        }
    }

    private void OnToggleFullscreen(object sender, RoutedEventArgs e)
    {
        if (_isFullscreen)
            ApplyCenteredShellLayout();
        else
            ApplyFullscreenShellLayout();

        ScheduleFitToWidth();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ApplyCenteredShellLayout();
        RebuildPages(preserveZoom: false);
        Dispatcher.BeginInvoke(() =>
        {
            FitToWidth(animate: false);
            PlayOpenAnimation();
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void PlayOpenAnimation()
    {
        if (TryFindResource("OpenStoryboard") is Storyboard storyboard)
        {
            storyboard.Begin(this, true);
            return;
        }

        DimOverlay.Opacity = 1;
        ShellRoot.Opacity = 1;
        SidePanel.Opacity = 1;
        FloatingBar.Opacity = 1;
        ShellScale.ScaleX = 1;
        ShellScale.ScaleY = 1;
        ShellTranslate.Y = 0;
        PanelSlide.X = 0;
        FloatingSlide.Y = 0;
        ShellScale.ScaleX = 1;
        ShellScale.ScaleY = 1;
    }

    private void OnShellMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Ignore drags that start on interactive controls inside the panel.
    }

    private void OnHeaderDrag(object sender, MouseButtonEventArgs e)
    {
        // Overlay window is maximized behind the dialog; dragging is not needed.
        // Double-click header toggles fullscreen for convenience.
        if (e.ClickCount == 2)
            OnToggleFullscreen(sender, e);
    }

    private void PopulatePrinters()
    {
        PrinterCombo.Items.Clear();
        try
        {
            var server = new LocalPrintServer();
            var queues = server.GetPrintQueues(new[]
            {
                EnumeratedPrintQueueTypes.Local,
                EnumeratedPrintQueueTypes.Connections
            }).Cast<PrintQueue>().OrderBy(q => q.FullName).ToList();

            foreach (var q in queues)
                PrinterCombo.Items.Add(new PrinterItem(q.FullName, q.Name));

            var preferred = server.DefaultPrintQueue?.FullName;
            if (!string.IsNullOrWhiteSpace(preferred))
            {
                var match = PrinterCombo.Items.Cast<PrinterItem>()
                    .FirstOrDefault(p => p.FullName.Equals(preferred, StringComparison.OrdinalIgnoreCase));
                if (match is not null)
                    PrinterCombo.SelectedItem = match;
            }

            if (PrinterCombo.SelectedItem is null && PrinterCombo.Items.Count > 0)
                PrinterCombo.SelectedIndex = 0;
        }
        catch
        {
            PrinterCombo.Items.Add(new PrinterItem("", "الطابعة الافتراضية"));
            PrinterCombo.SelectedIndex = 0;
        }
    }

    private void PopulatePaperSizes()
    {
        PaperSizeCombo.Items.Clear();
        foreach (var item in PrintPreviewPaperCatalog.Items)
            PaperSizeCombo.Items.Add(new OptionItem(item.Id, item.Label));

        var landscape = _initialPageSize.Width > _initialPageSize.Height;
        var portraitSize = landscape
            ? new Size(_initialPageSize.Height, _initialPageSize.Width)
            : _initialPageSize;

        var nearest = PrintPreviewPaperCatalog.Items
            .OrderBy(x => Math.Abs(x.Size.Width - portraitSize.Width) + Math.Abs(x.Size.Height - portraitSize.Height))
            .First();
        PaperSizeCombo.SelectedItem = PaperSizeCombo.Items.Cast<OptionItem>()
            .First(x => x.Id == nearest.Id);
    }

    private void PopulateOrientation()
    {
        OrientationCombo.Items.Clear();
        OrientationCombo.Items.Add(new OptionItem("Portrait", "عمودي"));
        OrientationCombo.Items.Add(new OptionItem("Landscape", "أفقي"));
        OrientationCombo.SelectedIndex = _initialPageSize.Width > _initialPageSize.Height ? 1 : 0;
    }

    private void PopulateMargins()
    {
        MarginsCombo.Items.Clear();
        MarginsCombo.Items.Add(new OptionItem("Normal", "عادية"));
        MarginsCombo.Items.Add(new OptionItem("Narrow", "ضيقة"));
        MarginsCombo.Items.Add(new OptionItem("Wide", "واسعة"));
        MarginsCombo.Items.Add(new OptionItem("Custom", "مخصصة"));
        MarginsCombo.SelectedIndex = 0;
        _customMargins = _initialPadding;
    }

    private void PopulateColorModes()
    {
        ColorModeCombo.Items.Clear();
        ColorModeCombo.Items.Add(new OptionItem("Color", "بالألوان"));
        ColorModeCombo.Items.Add(new OptionItem("Grayscale", "أبيض وأسود"));
        ColorModeCombo.SelectedIndex = 0;
    }

    private void OnSettingsChanged(object sender, SelectionChangedEventArgs e)
    {
        // Printer / color don't require page rebuild.
    }

    /// <summary>
    /// Sole open/close path for ModernCombo (no ToggleButton in template).
    /// Any click on the field chrome toggles the list.
    /// </summary>
    private void OnComboPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not ComboBox combo || !combo.IsEnabled)
            return;

        // Let item selection inside the popup work normally.
        if (e.OriginalSource is DependencyObject source
            && FindAncestor<ComboBoxItem>(source) is not null)
            return;

        combo.Focus();
        combo.IsDropDownOpen = !combo.IsDropDownOpen;
        e.Handled = true;
    }

    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match)
                return match;
            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }

    private void OnLayoutSettingsChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _suppressLayoutEvents || _isRebuilding || e.AddedItems.Count == 0)
            return;
        ScheduleRebuildPages(preserveZoom: true);
    }

    private void OnMarginsChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _suppressLayoutEvents || _isRebuilding || e.AddedItems.Count == 0)
            return;

        var isCustom = (MarginsCombo.SelectedItem as OptionItem)?.Id == "Custom";
        CustomMarginsPanel.Visibility = isCustom ? Visibility.Visible : Visibility.Collapsed;
        if (isCustom)
            SyncCustomMarginFields(_customMargins ?? _initialPadding);
        ScheduleRebuildPages(preserveZoom: true);
    }

    private void OnCustomMarginCommit(object sender, RoutedEventArgs e)
    {
        if ((MarginsCombo.SelectedItem as OptionItem)?.Id != "Custom")
            return;

        if (TryReadCustomMargins(out var thickness))
        {
            _customMargins = thickness;
            ScheduleRebuildPages(preserveZoom: true);
        }
    }

    private void OnNumericSpinnerUp(object sender, RoutedEventArgs e) =>
        NudgeNumericField(sender, +1);

    private void OnNumericSpinnerDown(object sender, RoutedEventArgs e) =>
        NudgeNumericField(sender, -1);

    private void NudgeNumericField(object sender, int delta)
    {
        if (sender is not FrameworkElement { Tag: TextBox box })
            return;

        var isCopies = ReferenceEquals(box, CopiesBox);
        var min = isCopies ? 1 : 0;
        var max = isCopies ? 99 : 200;
        var step = isCopies ? 1 : 1;

        if (!double.TryParse(box.Text?.Trim(), out var value))
            value = min;

        value = Math.Clamp(value + (delta * step), min, max);
        box.Text = isCopies ? ((int)value).ToString() : value.ToString("0");

        if (isCopies)
            return;

        OnCustomMarginCommit(box, new RoutedEventArgs());
    }

    private bool TryReadCustomMargins(out Thickness thickness)
    {
        thickness = default;
        if (!TryParseDip(MarginTopBox.Text, out var top)
            || !TryParseDip(MarginBottomBox.Text, out var bottom)
            || !TryParseDip(MarginLeftBox.Text, out var left)
            || !TryParseDip(MarginRightBox.Text, out var right))
            return false;

        thickness = new Thickness(left, top, right, bottom);
        return true;
    }

    private static bool TryParseDip(string? text, out double value)
    {
        value = 0;
        if (!double.TryParse(text?.Trim(), out value))
            return false;
        value = Math.Clamp(value, 0, 200);
        return true;
    }

    private void SyncCustomMarginFields(Thickness padding)
    {
        MarginTopBox.Text = padding.Top.ToString("0");
        MarginBottomBox.Text = padding.Bottom.ToString("0");
        MarginLeftBox.Text = padding.Left.ToString("0");
        MarginRightBox.Text = padding.Right.ToString("0");
    }

    private Size GetSelectedPageSize()
    {
        var paperId = (PaperSizeCombo.SelectedItem as OptionItem)?.Id ?? "A4";
        var landscape = (OrientationCombo.SelectedItem as OptionItem)?.Id == "Landscape";
        return PrintPreviewPaperCatalog.Resolve(paperId, landscape);
    }

    private Thickness GetSelectedMargins()
    {
        var id = (MarginsCombo.SelectedItem as OptionItem)?.Id ?? "Normal";
        var pageSize = GetSelectedPageSize();

        Thickness raw;
        if (id == "Custom")
        {
            if (TryReadCustomMargins(out var custom))
            {
                _customMargins = custom;
                raw = custom;
            }
            else
            {
                raw = _customMargins ?? _initialPadding;
            }
        }
        else
        {
            var preset = id switch
            {
                "Narrow" => PrintPreviewMarginPreset.Narrow,
                "Wide" => PrintPreviewMarginPreset.Wide,
                _ => PrintPreviewMarginPreset.Normal
            };
            raw = PrintPreviewMarginPresets.Get(preset, _initialPadding);
        }

        return ClampMargins(raw, pageSize);
    }

    private static Thickness ClampMargins(Thickness margins, Size pageSize)
    {
        // Keep enough content width so fixed-layout RTL reports do not overflow left.
        const double minContentWidth = 320;
        const double minContentHeight = 240;
        var maxH = Math.Max(8, (pageSize.Width - minContentWidth) / 2);
        var maxV = Math.Max(8, (pageSize.Height - minContentHeight) / 2);
        return new Thickness(
            Math.Clamp(margins.Left, 0, maxH),
            Math.Clamp(margins.Top, 0, maxV),
            Math.Clamp(margins.Right, 0, maxH),
            Math.Clamp(margins.Bottom, 0, maxV));
    }

    private void ClearPageCards()
    {
        foreach (var card in _pageCards)
        {
            if (card.Child is DocumentPagePresenter presenter)
                presenter.Detach();
            card.Child = null;
        }

        PagesHost.Children.Clear();
        _pageCards = [];

        foreach (var page in _documentPages)
        {
            try { page.Dispose(); }
            catch { /* ignore */ }
        }

        _documentPages.Clear();
        PagesHost.UpdateLayout();
    }

    private void RebuildPages(bool preserveZoom)
    {
        if (_isRebuilding)
            return;

        _isRebuilding = true;
        _suppressLayoutEvents = true;
        try
        {
            // CRITICAL: detach page visuals BEFORE GetPage — paginator reuses the same Visuals.
            ClearPageCards();

            var pageSize = GetSelectedPageSize();
            var margins = GetSelectedMargins();
            var documentFlow = _document.FlowDirection;

            _document.PagePadding = margins;
            DocumentPrintHelper.ApplyPageLayout(_document, pageSize);
            _document.FlowDirection = documentFlow == FlowDirection.LeftToRight
                ? FlowDirection.LeftToRight
                : FlowDirection.RightToLeft;

            var paginator = ((IDocumentPaginatorSource)_document).DocumentPaginator;
            paginator.PageSize = pageSize;
            paginator.ComputePageCount();
            _pageCount = Math.Max(1, paginator.PageCount);
            _currentPage = Math.Clamp(_currentPage, 1, _pageCount);
            PageCountRun.Text = _pageCount.ToString();
            PageInput.Text = _currentPage.ToString();

            PagesHost.FlowDirection = FlowDirection.LeftToRight;
            var animateCards = !preserveZoom;

            for (var i = 0; i < _pageCount; i++)
            {
                DocumentPage page;
                try
                {
                    page = paginator.GetPage(i);
                }
                catch
                {
                    continue;
                }

                _documentPages.Add(page);

                var paper = new Border
                {
                    Width = pageSize.Width,
                    Height = pageSize.Height,
                    Background = Brushes.White,
                    Margin = new Thickness(0, 0, 0, 24),
                    SnapsToDevicePixels = true,
                    FlowDirection = FlowDirection.LeftToRight,
                    CornerRadius = new CornerRadius(2),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(0xD1, 0xD5, 0xDB)),
                    BorderThickness = new Thickness(1),
                    Child = new DocumentPagePresenter(page),
                    Opacity = animateCards ? 0 : 1
                };

                _pageCards.Add(paper);
                PagesHost.Children.Add(paper);

                if (animateCards)
                {
                    var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160))
                    {
                        BeginTime = TimeSpan.FromMilliseconds(25 * Math.Min(i, 4)),
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                    };
                    paper.BeginAnimation(UIElement.OpacityProperty, fade);
                }
            }

            // Always fit width after rebuild — orientation/paper changes need a fresh fit.
            FitToWidth(animate: false);
            PreviewScroll.ScrollToHorizontalOffset(0);
            SyncPageRangeFields();
        }
        finally
        {
            _suppressLayoutEvents = false;
            _isRebuilding = false;
        }
    }

    private void ApplyZoom(double percent, bool animate = true)
    {
        var pageWidth = GetCurrentPageWidth();
        if (pageWidth <= 0)
            pageWidth = 1;

        var maxWidth = GetPreviewContentWidth();
        var maxFit = maxWidth / pageWidth * 100.0;
        _zoomPercent = Math.Clamp(percent, MinZoom, Math.Min(MaxZoom, maxFit));

        // Viewbox width == on-screen page width; never wider than PagesViewport.
        var targetWidth = Math.Min(pageWidth * (_zoomPercent / 100.0), maxWidth);
        if (targetWidth < 40)
            targetWidth = Math.Max(40, maxWidth);

        _zoomPercent = targetWidth / pageWidth * 100.0;

        PagesViewbox.BeginAnimation(FrameworkElement.WidthProperty, null);
        PagesViewbox.MaxWidth = maxWidth;

        if (!animate)
        {
            PagesViewbox.Width = targetWidth;
        }
        else
        {
            var from = PagesViewbox.ActualWidth > 0 ? PagesViewbox.ActualWidth : targetWidth;
            var anim = new DoubleAnimation(from, targetWidth, TimeSpan.FromMilliseconds(140))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            PagesViewbox.BeginAnimation(FrameworkElement.WidthProperty, anim);
        }

        ZoomLabel.Text = $"{_zoomPercent:0}%";
        PreviewScroll.ScrollToHorizontalOffset(0);
    }

    private double GetCurrentPageWidth() =>
        _document.PageWidth > 0 ? _document.PageWidth : _initialPageSize.Width;

    private double GetCurrentPageHeight() =>
        _document.PageHeight > 0 ? _document.PageHeight : _initialPageSize.Height;

    private double GetPreviewContentWidth()
    {
        // Prefer the stretch host (margins already applied) so left/right never clip.
        if (PagesViewport?.ActualWidth > 1)
            return PagesViewport.ActualWidth;

        var viewport = PreviewScroll.ViewportWidth;
        if (viewport <= 1)
            viewport = PreviewCanvas.ActualWidth;
        return Math.Max(80, viewport - 32);
    }

    private double GetFitWidthPercent()
    {
        var pageWidth = GetCurrentPageWidth();
        var available = GetPreviewContentWidth();
        if (pageWidth <= 0)
            return 100;
        return available / pageWidth * 100.0;
    }

    private void FitToWidth(bool animate = true)
    {
        ApplyZoom(GetFitWidthPercent(), animate);
    }

    private void FitToPage()
    {
        var pageWidth = GetCurrentPageWidth();
        var pageHeight = GetCurrentPageHeight();
        var viewportW = GetPreviewContentWidth();
        var viewportH = PreviewScroll.ViewportHeight > 1
            ? PreviewScroll.ViewportHeight - 100
            : PreviewCanvas.ActualHeight - 100;
        if (viewportW <= 0 || viewportH <= 0 || pageWidth <= 0 || pageHeight <= 0)
        {
            FitToWidth();
            return;
        }

        var zoom = Math.Min(viewportW / pageWidth, viewportH / pageHeight) * 100.0;
        ApplyZoom(zoom);
    }

    private void ScrollToCurrentPage()
    {
        if (_pageCards.Count == 0)
            return;

        _updatingPageFromScroll = true;
        try
        {
            var index = Math.Clamp(_currentPage - 1, 0, _pageCards.Count - 1);
            var card = _pageCards[index];
            card.BringIntoView();
            PageInput.Text = _currentPage.ToString();
        }
        finally
        {
            Dispatcher.BeginInvoke(() => _updatingPageFromScroll = false, DispatcherPriority.Background);
        }
    }

    private void OnPreviewScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (_updatingPageFromScroll || _isRebuilding || _pageCards.Count == 0)
            return;
        if (Math.Abs(e.VerticalChange) < 0.5 && e.ExtentHeightChange == 0)
            return;

        UpdateCurrentPageFromScroll();
    }

    private void UpdateCurrentPageFromScroll()
    {
        if (_pageCards.Count == 0 || PreviewScroll.ViewportHeight <= 0)
            return;

        var viewportMid = PreviewScroll.ViewportHeight / 2.0;
        var bestIndex = 0;
        var bestDist = double.MaxValue;

        for (var i = 0; i < _pageCards.Count; i++)
        {
            var card = _pageCards[i];
            GeneralTransform t;
            try
            {
                t = card.TransformToVisual(PreviewScroll);
            }
            catch
            {
                continue;
            }

            var top = t.Transform(new Point(0, 0)).Y;
            var bottom = t.Transform(new Point(0, card.RenderSize.Height)).Y;
            var cardMid = (top + bottom) / 2.0;
            var dist = Math.Abs(cardMid - viewportMid);
            if (dist < bestDist)
            {
                bestDist = dist;
                bestIndex = i;
            }
        }

        var page = bestIndex + 1;
        if (page == _currentPage)
            return;

        _updatingPageFromScroll = true;
        try
        {
            _currentPage = page;
            PageInput.Text = _currentPage.ToString();
        }
        finally
        {
            _updatingPageFromScroll = false;
        }
    }

    private void SyncPageRangeFields()
    {
        if (PageFromBox is null || PageToBox is null)
            return;
        PageFromBox.Text = "1";
        PageToBox.Text = Math.Max(1, _pageCount).ToString();
        if (PrintAllPagesRadio is not null)
            PrintAllPagesRadio.IsChecked = true;
        if (PrintRangeRadio is not null)
            PrintRangeRadio.IsChecked = false;
        _printAllPages = true;
        UpdatePageRangeEnabled();
    }

    private void OnMoreSettingsClick(object sender, RoutedEventArgs e)
    {
        if (MoreSettingsPanel is null)
            return;

        var open = MoreSettingsPanel.Visibility != Visibility.Visible;
        MoreSettingsPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;

        MoreSettingsButton.ApplyTemplate();
        if (MoreSettingsButton.Template?.FindName("MoreSettingsChevron", MoreSettingsButton) is TextBlock chevron)
            chevron.Text = open ? "\uE70E" : "\uE70D";
    }

    private void OnPrintPagesModeChanged(object sender, RoutedEventArgs e)
    {
        _printAllPages = PrintAllPagesRadio?.IsChecked == true;
        UpdatePageRangeEnabled();
    }

    private void UpdatePageRangeEnabled()
    {
        var enable = !_printAllPages;
        if (PageRangeGrid is not null) PageRangeGrid.IsEnabled = enable;
        if (PageFromBox is not null) PageFromBox.IsEnabled = enable;
        if (PageToBox is not null) PageToBox.IsEnabled = enable;
    }

    private (int From, int To) GetSelectedPageRange()
    {
        if (_printAllPages || PrintAllPagesRadio?.IsChecked != false)
            return (1, Math.Max(1, _pageCount));

        if (!int.TryParse(PageFromBox?.Text?.Trim(), out var from))
            from = 1;
        if (!int.TryParse(PageToBox?.Text?.Trim(), out var to))
            to = _pageCount;

        from = Math.Clamp(from, 1, Math.Max(1, _pageCount));
        to = Math.Clamp(to, from, Math.Max(1, _pageCount));
        return (from, to);
    }

    private DocumentPaginator CreatePrintPaginator(Size printSize)
    {
        DocumentPrintHelper.ApplyPageLayout(_document, printSize);
        var source = ((IDocumentPaginatorSource)_document).DocumentPaginator;
        source.PageSize = printSize;
        source.ComputePageCount();

        var (from, to) = GetSelectedPageRange();
        if (from <= 1 && to >= source.PageCount)
            return source;

        return new PageRangeDocumentPaginator(source, from, to);
    }

    private void OnZoomIn(object sender, RoutedEventArgs e) => ApplyZoom(_zoomPercent + ZoomStep);
    private void OnZoomOut(object sender, RoutedEventArgs e) => ApplyZoom(_zoomPercent - ZoomStep);
    private void OnFitPage(object sender, RoutedEventArgs e) => FitToPage();
    private void OnFitWidth(object sender, RoutedEventArgs e) => FitToWidth();

    private void OnPrevPage(object sender, RoutedEventArgs e)
    {
        if (_currentPage <= 1) return;
        _currentPage--;
        ScrollToCurrentPage();
    }

    private void OnNextPage(object sender, RoutedEventArgs e)
    {
        if (_currentPage >= _pageCount) return;
        _currentPage++;
        ScrollToCurrentPage();
    }

    private void OnPageInputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        if (!int.TryParse(PageInput.Text.Trim(), out var page))
            return;
        _currentPage = Math.Clamp(page, 1, _pageCount);
        ScrollToCurrentPage();
        e.Handled = true;
    }

    private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control)
            return;

        ApplyZoom(_zoomPercent + (e.Delta > 0 ? ZoomStep : -ZoomStep));
        e.Handled = true;
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (e.Key == Key.P)
            {
                OnPrintClick(sender, e);
                e.Handled = true;
                return;
            }

            if (e.Key == Key.OemPlus || e.Key == Key.Add)
            {
                ApplyZoom(_zoomPercent + ZoomStep);
                e.Handled = true;
                return;
            }

            if (e.Key == Key.OemMinus || e.Key == Key.Subtract)
            {
                ApplyZoom(_zoomPercent - ZoomStep);
                e.Handled = true;
                return;
            }

            if (e.Key == Key.D0 || e.Key == Key.NumPad0)
            {
                ApplyZoom(100);
                e.Handled = true;
                return;
            }
        }

        if (e.Key == Key.F11)
        {
            OnToggleFullscreen(sender, e);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape)
        {
            if (_isFullscreen)
            {
                ApplyCenteredShellLayout();
                Dispatcher.BeginInvoke(() => FitToWidth(), System.Windows.Threading.DispatcherPriority.Render);
            }
            else
            {
                Close();
            }

            e.Handled = true;
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private int GetCopies()
    {
        if (!int.TryParse(CopiesBox.Text.Trim(), out var copies) || copies < 1)
            return -1;
        return copies;
    }

    private PrintQueue? ResolveSelectedQueue()
    {
        try
        {
            var selected = PrinterCombo.SelectedItem as PrinterItem;
            var server = new LocalPrintServer();
            if (selected is null || string.IsNullOrWhiteSpace(selected.FullName))
                return server.DefaultPrintQueue;

            return server.GetPrintQueues(new[]
                {
                    EnumeratedPrintQueueTypes.Local,
                    EnumeratedPrintQueueTypes.Connections
                })
                .Cast<PrintQueue>()
                .FirstOrDefault(q => q.FullName.Equals(selected.FullName, StringComparison.OrdinalIgnoreCase)
                                     || q.Name.Equals(selected.Name, StringComparison.OrdinalIgnoreCase))
                   ?? server.DefaultPrintQueue;
        }
        catch
        {
            return null;
        }
    }

    private void ApplyPrintTicket(PrintDialog dialog, int copies)
    {
        try
        {
            dialog.PrintTicket.CopyCount = copies;
        }
        catch
        {
            // Some drivers reject CopyCount.
        }

        try
        {
            var colorId = (ColorModeCombo.SelectedItem as OptionItem)?.Id;
            dialog.PrintTicket.OutputColor = colorId == "Grayscale"
                ? OutputColor.Grayscale
                : OutputColor.Color;
        }
        catch
        {
            // Driver may not support OutputColor.
        }

        try
        {
            var landscape = (OrientationCombo.SelectedItem as OptionItem)?.Id == "Landscape";
            dialog.PrintTicket.PageOrientation = landscape
                ? PageOrientation.Landscape
                : PageOrientation.Portrait;
        }
        catch
        {
            // ignore
        }
    }

    private void PrepareDocumentForPrint(out Size printSize)
    {
        printSize = GetSelectedPageSize();
        _document.PagePadding = GetSelectedMargins();
        DocumentPrintHelper.ApplyPageLayout(_document, printSize);
    }

    private void OnPrintClick(object sender, RoutedEventArgs e)
    {
        var copies = GetCopies();
        if (copies < 1)
        {
            MessageBox.Show(this, "أدخل عدداً صحيحاً للنسخ (1 أو أكثر).", "طباعة",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        PrepareDocumentForPrint(out var printSize);

        var printDialog = new PrintDialog();
        var queue = ResolveSelectedQueue();
        if (queue is not null)
            printDialog.PrintQueue = queue;

        // Keep preview page geometry so content does not reflow unexpectedly.
        // Prefer printer printable width only when it is narrower than our layout width.
        var printableWidth = printDialog.PrintableAreaWidth > 0
            ? printDialog.PrintableAreaWidth
            : printSize.Width;
        if (printableWidth > 0 && printableWidth < printSize.Width)
            printSize = new Size(printableWidth, printSize.Height);

        var paginator = CreatePrintPaginator(printSize);
        ApplyPrintTicket(printDialog, copies);

        try
        {
            printDialog.PrintDocument(paginator, _jobName);
        }
        catch
        {
            for (var i = 0; i < copies; i++)
                printDialog.PrintDocument(paginator, _jobName);
        }

        Close();
    }

    private void OnSavePdfClick(object sender, RoutedEventArgs e)
    {
        var copies = Math.Max(1, GetCopies());
        PrepareDocumentForPrint(out var printSize);

        PrintQueue? pdfQueue = null;
        try
        {
            var server = new LocalPrintServer();
            pdfQueue = server.GetPrintQueues(new[]
                {
                    EnumeratedPrintQueueTypes.Local,
                    EnumeratedPrintQueueTypes.Connections
                })
                .Cast<PrintQueue>()
                .FirstOrDefault(q =>
                    q.Name.Contains("PDF", StringComparison.OrdinalIgnoreCase)
                    || q.FullName.Contains("PDF", StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            // fall through
        }

        if (pdfQueue is null)
        {
            var dialog = new SaveFileDialog
            {
                Filter = "PDF|*.pdf",
                FileName = SanitizeFileName(_jobName) + ".pdf",
                Title = "حفظ التقرير PDF"
            };
            if (dialog.ShowDialog(this) != true)
                return;

            MessageBox.Show(this,
                "لم يتم العثور على طابعة PDF في النظام.\nاختر «Microsoft Print to PDF» من قائمة الطابعات ثم اضغط طباعة.",
                "حفظ PDF",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            // Select PDF-like item if user adds one later; still open print path via selected printer.
            var printDialogFallback = new PrintDialog();
            var paginatorFallback = CreatePrintPaginator(printSize);
            if (printDialogFallback.ShowDialog() == true)
                printDialogFallback.PrintDocument(paginatorFallback, _jobName);
            return;
        }

        var printDialog = new PrintDialog { PrintQueue = pdfQueue };
        var paginator = CreatePrintPaginator(printSize);
        ApplyPrintTicket(printDialog, copies);

        try
        {
            printDialog.PrintDocument(paginator, _jobName);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"تعذر حفظ PDF:\n{ex.Message}", "حفظ PDF",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static string SanitizeFileName(string name)
    {
        foreach (var c in System.IO.Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return string.IsNullOrWhiteSpace(name) ? "report" : name.Trim();
    }

    private sealed record PrinterItem(string FullName, string Name)
    {
        public override string ToString() => string.IsNullOrWhiteSpace(Name) ? FullName : Name;
    }

    private sealed record OptionItem(string Id, string Label)
    {
        public override string ToString() => Label;
    }
}
