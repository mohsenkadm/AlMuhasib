using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using AlMuhasib.UI.ViewModels;
using AlMuhasib.UI.Windows;

namespace AlMuhasib.UI.Views;

public partial class VouchersView : UserControl
{
    private VouchersViewModel? _viewModel;
    private VoucherAttachmentsWindow? _attachmentsWindow;
    private bool _openingAttachments;

    public VouchersView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Unloaded += OnUnloaded;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        DetachViewModel();
        _viewModel = e.NewValue as VouchersViewModel;
        if (_viewModel is null)
            return;

        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        if (_viewModel.IsAttachmentsDialogOpen)
            OpenAttachmentsWindow();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(VouchersViewModel.IsAttachmentsDialogOpen) || _viewModel is null)
            return;

        if (_viewModel.IsAttachmentsDialogOpen)
            OpenAttachmentsWindow();
        else
            CloseAttachmentsWindow();
    }

    private void OpenAttachmentsWindow()
    {
        if (_openingAttachments || _attachmentsWindow is not null || _viewModel is null)
            return;

        _openingAttachments = true;
        try
        {
            var owner = Window.GetWindow(this) ?? Application.Current?.MainWindow;
            _attachmentsWindow = new VoucherAttachmentsWindow
            {
                DataContext = _viewModel,
                Owner = owner,
                WindowStartupLocation = owner is null
                    ? WindowStartupLocation.CenterScreen
                    : WindowStartupLocation.CenterOwner
            };
            _attachmentsWindow.Closed += OnAttachmentsWindowClosed;
            _attachmentsWindow.ShowDialog();
        }
        finally
        {
            _openingAttachments = false;
        }
    }

    private void OnAttachmentsWindowClosed(object? sender, EventArgs e)
    {
        if (_attachmentsWindow is not null)
            _attachmentsWindow.Closed -= OnAttachmentsWindowClosed;

        _attachmentsWindow = null;
    }

    private void CloseAttachmentsWindow()
    {
        if (_attachmentsWindow is null)
            return;

        _attachmentsWindow.Close();
        _attachmentsWindow = null;
    }

    private void DetachViewModel()
    {
        if (_viewModel is not null)
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;

        CloseAttachmentsWindow();
        _viewModel = null;
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) => DetachViewModel();
}
