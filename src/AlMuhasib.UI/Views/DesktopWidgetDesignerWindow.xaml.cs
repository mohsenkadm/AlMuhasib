using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using AlMuhasib.UI.ViewModels;
using Qaid.Widgets.Catalog;
using Qaid.Widgets.Config;
using Qaid.Widgets.Models;
using Qaid.Widgets.Presentation;

namespace AlMuhasib.UI.Views;

public partial class DesktopWidgetDesignerWindow : Window
{
    private DesktopWidgetsViewModel? _vm;
    private bool _closingFromViewModel;

    public DesktopWidgetDesignerWindow() => InitializeComponent();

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
        if (!_closingFromViewModel && _vm?.IsDesignerOpen == true)
            _vm.CancelDesignerCommand.Execute(null);
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DesktopWidgetsViewModel.DesignerRevision)
            or nameof(DesktopWidgetsViewModel.PreviewDarkTheme)
            or nameof(DesktopWidgetsViewModel.SelectedWidget))
        {
            RenderFace();
        }
    }

    private void DesignerField_Changed(object sender, RoutedEventArgs e) =>
        _vm?.RefreshDesignerPreview();

    private void RenderFace()
    {
        if (_vm?.Draft is null || _vm.SelectedWidget is null)
            return;
        var def = WidgetCatalog.Find(_vm.SelectedWidget.Id);
        if (def is null)
            return;
        BindHost(DesignerFaceHost, _vm.ResolveSnapshot(def.Id), _vm.Draft, _vm.PreviewDarkTheme);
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
