using System.ComponentModel;
using System.Windows;
using AlMuhasib.UI.ViewModels;

namespace AlMuhasib.UI.Windows;

public partial class VoucherAttachmentsWindow : Window
{
    private VouchersViewModel? _viewModel;
    private bool _closingFromViewModel;

    public VoucherAttachmentsWindow()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Closed += OnClosed;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_viewModel is not null)
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;

        _viewModel = e.NewValue as VouchersViewModel;
        if (_viewModel is not null)
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(VouchersViewModel.IsAttachmentsDialogOpen))
            return;

        if (_viewModel is { IsAttachmentsDialogOpen: false } && IsVisible)
        {
            _closingFromViewModel = true;
            Close();
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        if (_viewModel is not null)
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;

        if (!_closingFromViewModel && _viewModel is { IsAttachmentsDialogOpen: true })
            _viewModel.CloseVoucherAttachmentsCommand.Execute(null);

        DataContextChanged -= OnDataContextChanged;
        Closed -= OnClosed;
    }
}
