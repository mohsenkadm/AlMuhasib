using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using AlMuhasib.UI.ViewModels;
using Qaid.Widgets.Catalog;
using Qaid.Widgets.Config;
using Qaid.Widgets.Models;
using Qaid.Widgets.Presentation;

namespace AlMuhasib.UI.Views;

public partial class DesktopWidgetPreviewWindow : Window
{
    private DesktopWidgetsViewModel? _vm;
    private bool _closingFromViewModel;

    public DesktopWidgetPreviewWindow() => InitializeComponent();

    public void Bind(DesktopWidgetsViewModel vm)
    {
        if (_vm is not null)
            _vm.PropertyChanged -= ViewModel_PropertyChanged;
        _vm = vm;
        DataContext = vm;
        _vm.PropertyChanged += ViewModel_PropertyChanged;
        RenderFace();
    }

    public void CloseFromViewModel()
    {
        if (!IsVisible && !IsLoaded)
            return;
        _closingFromViewModel = true;
        Close();
    }

    private void Window_Loaded(object sender, RoutedEventArgs e) => RenderFace();

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_vm is not null)
            _vm.PropertyChanged -= ViewModel_PropertyChanged;
        if (!_closingFromViewModel && _vm?.IsPreviewOpen == true)
            _vm.ClosePreviewCommand.Execute(null);
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DesktopWidgetsViewModel.DesignerRevision)
            or nameof(DesktopWidgetsViewModel.PreviewDarkTheme)
            or nameof(DesktopWidgetsViewModel.SelectedWidget)
            or nameof(DesktopWidgetsViewModel.IsPreviewOpen))
        {
            RenderFace();
        }
    }

    private void RenderFace()
    {
        if (_vm?.SelectedWidget is null)
            return;
        var def = WidgetCatalog.Find(_vm.SelectedWidget.Id);
        if (def is null)
            return;
        var previewInstance = (_vm.FindInstanceByWidget(def.Id) ?? WidgetConfigStore.CreateInstance(def.Id, 0, 0, 0)).Clone();
        previewInstance.Size = def.DefaultSize;
        BindHost(PreviewFaceHost, _vm.ResolveSnapshot(def.Id), previewInstance, _vm.PreviewDarkTheme);
    }

    private static void BindHost(ContentControl host, WidgetSnapshot snapshot, WidgetInstanceSettings instance, bool dark)
    {
        var face = host.Content as WidgetFace ?? new WidgetFace();
        var (width, height) = WidgetMetrics.GetSize(instance);
        face.Width = width;
        face.Height = height;
        face.Bind(snapshot, instance, dark, compactPreview: false, showFooter: true);
        host.Content = face;
        host.Width = width;
        host.Height = height;
    }
}
