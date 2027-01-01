using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using AlMuhasib.UI.Models.InvoiceDesign;
using AlMuhasib.UI.ViewModels.InvoiceDesign;

namespace AlMuhasib.UI.Views.InvoiceDesign;

public partial class InvoiceTemplateDesignerView : UserControl
{
    private const double PanelDefaultWidth = 300;
    private const double PanelMinWidth = 220;
    private const double PanelMaxWidth = 520;

    private double _propsResizeStartWidth = PanelDefaultWidth;
    private double _propsResizeOriginScreenX;
    private double _libraryResizeStartWidth = PanelDefaultWidth;
    private double _libraryResizeOriginScreenX;

    public InvoiceTemplateDesignerView()
    {
        InitializeComponent();
        var brandingGroup = $"BrandingMode_{Guid.NewGuid():N}";
        BrandingPrintRadio.GroupName = brandingGroup;
        BrandingCustomRadio.GroupName = brandingGroup;
        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) => BindPrintVisual();
        Unloaded += OnUnloaded;
    }

    private void BrandingPrint_Checked(object sender, RoutedEventArgs e)
    {
        Vm?.SelectPrintSettingsBranding();
    }

    private void BrandingCustom_Checked(object sender, RoutedEventArgs e)
    {
        Vm?.SelectCustomBranding();
    }

    private InvoiceTemplateDesignerViewModel? Vm => DataContext as InvoiceTemplateDesignerViewModel;

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        BindPrintVisual();
    }

    private void BindPrintVisual()
    {
        if (Vm is null) return;
        Vm.PrintVisual = DesignCanvas.PaperVisual;
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        // Studio navigation already confirms unsaved changes before replacing content.
        // Prompting again during Unloaded re-enters the dialog and can overflow the stack.
        if (Vm is { IsStudioHosted: true })
            return;

        if (Vm is not null && !Vm.ConfirmDiscardIfDirty())
        {
            // User cancelled — nothing else we can do inside a tab unload;
            // MainWindow tab close should ideally call ConfirmDiscardIfDirty first.
        }
    }

    private void LibraryItem_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;
        if (sender is not FrameworkElement fe || fe.DataContext is not ElementLibraryItem item)
            return;

        var data = new DataObject();
        data.SetData(typeof(ElementLibraryItem), item);
        data.SetData(DataFormats.StringFormat, item.DragPayload);
        DragDrop.DoDragDrop(fe, data, DragDropEffects.Copy);
    }

    private void LibraryItem_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount < 2) return;
        if (Vm is null) return;
        if (sender is not FrameworkElement fe || fe.DataContext is not ElementLibraryItem item)
            return;

        var x = Math.Max(40, (Vm.PageWidth / 2) - 60);
        var y = Math.Max(40, (Vm.PageHeight / 2) - 20);
        Vm.AddElementFromLibrary(item, x, y);
        e.Handled = true;
    }

    // ── خصائص: يمين الشاشة في RTL — السحب لليسار يوسّع ──

    private void PropsResize_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount < 2)
            return;

        SetColumnWidth(PropsColumn, PanelDefaultWidth);
        e.Handled = true;
    }

    private void PropsResize_DragStarted(object sender, DragStartedEventArgs e)
    {
        _propsResizeStartWidth = PropsColumn.ActualWidth > 0 ? PropsColumn.ActualWidth : PanelDefaultWidth;
        _propsResizeOriginScreenX = PointToScreen(Mouse.GetPosition(this)).X;
    }

    private void PropsResize_DragDelta(object sender, DragDeltaEventArgs e)
    {
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        if (dpi < 0.25) dpi = 1;

        var currentScreenX = PointToScreen(Mouse.GetPosition(this)).X;
        // لوحة الخصائص على اليمين: السحب لليسار (X أصغر) يوسّعها.
        var delta = (_propsResizeOriginScreenX - currentScreenX) / dpi;
        SetColumnWidth(PropsColumn, _propsResizeStartWidth + delta);
    }

    private void PropsResize_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        if (e.Canceled)
            SetColumnWidth(PropsColumn, _propsResizeStartWidth);
    }

    // ── مكتبة: يسار الشاشة في RTL — السحب لليمين يوسّع ──

    private void LibraryResize_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount < 2)
            return;

        SetColumnWidth(LibraryColumn, PanelDefaultWidth);
        e.Handled = true;
    }

    private void LibraryResize_DragStarted(object sender, DragStartedEventArgs e)
    {
        _libraryResizeStartWidth = LibraryColumn.ActualWidth > 0 ? LibraryColumn.ActualWidth : PanelDefaultWidth;
        _libraryResizeOriginScreenX = PointToScreen(Mouse.GetPosition(this)).X;
    }

    private void LibraryResize_DragDelta(object sender, DragDeltaEventArgs e)
    {
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        if (dpi < 0.25) dpi = 1;

        var currentScreenX = PointToScreen(Mouse.GetPosition(this)).X;
        // مكتبة العناصر على اليسار: السحب لليمين (X أكبر) يوسّعها.
        var delta = (currentScreenX - _libraryResizeOriginScreenX) / dpi;
        SetColumnWidth(LibraryColumn, _libraryResizeStartWidth + delta);
    }

    private void LibraryResize_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        if (e.Canceled)
            SetColumnWidth(LibraryColumn, _libraryResizeStartWidth);
    }

    private static void SetColumnWidth(ColumnDefinition column, double width)
    {
        var clamped = Math.Clamp(width, PanelMinWidth, PanelMaxWidth);
        column.Width = new GridLength(clamped);
    }
}
