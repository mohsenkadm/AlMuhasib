using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.Helpers;
using AlMuhasib.UI.ViewModels;
using AlMuhasib.UI.ViewModels.InvoiceDesign;
using MaterialDesignThemes.Wpf;

namespace AlMuhasib.UI.Views.InvoiceDesign;

public partial class InvoiceDesignStudioWindow : Window
{
    private bool _forceClose;
    private bool _closePromptHandled;

    public InvoiceDesignStudioWindow()
    {
        InitializeComponent();
        WindowWorkAreaHelper.Enable(this);
        StateChanged += (_, _) => UpdateMaximizeIcon();
        Closing += OnClosing;
        UpdateMaximizeIcon();
    }

    public InvoiceTemplateDesignerViewModel? ActiveDesigner { get; private set; }

    public void ShowGallery(InvoiceTemplateGalleryView gallery)
    {
        ActiveDesigner = null;
        StudioHost.Content = gallery;
        SetTitle("إدارة قوالب فواتير المبيعات");
    }

    public void ShowDesigner(InvoiceTemplateDesignerView designer, InvoiceTemplateDesignerViewModel viewModel)
    {
        ActiveDesigner = viewModel;
        StudioHost.Content = designer;
        SetTitle(viewModel.TemplateName);
    }

    public void ForceClose()
    {
        _forceClose = true;
        Close();
    }

    private void SetTitle(string subtitle)
    {
        TitleText.Text = string.IsNullOrWhiteSpace(subtitle)
            ? "تصميم فواتير المبيعات"
            : subtitle;
        Title = $"تصميم فواتير المبيعات — {TitleText.Text}";
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }

        if (e.LeftButton == MouseButtonState.Pressed)
            DragMove();
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState.Minimized;

    private void MaximizeButton_Click(object sender, RoutedEventArgs e) =>
        ToggleMaximize();

    private void CloseButton_Click(object sender, RoutedEventArgs e) =>
        Close();

    private void ToggleMaximize() =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void UpdateMaximizeIcon()
    {
        if (MaximizeIcon is null)
            return;

        MaximizeIcon.Kind = WindowState == WindowState.Maximized
            ? PackIconKind.WindowRestore
            : PackIconKind.WindowMaximize;
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_forceClose || _closePromptHandled)
            return;

        if (ActiveDesigner is null || !ActiveDesigner.HasUnsavedChanges)
            return;

        if (ActiveDesigner.SupportsSaveBeforeLeave)
        {
            var choice = BeautifulMessageDialog.ShowSaveDiscardCancel(
                "لديك تعديلات غير محفوظة على القالب.\nهل تريد حفظها قبل الإغلاق؟");

            if (choice == UnsavedChangesDialogResult.Cancel)
            {
                e.Cancel = true;
                return;
            }

            if (choice == UnsavedChangesDialogResult.Save)
            {
                var saved = ActiveDesigner.SavePendingChangesAsync().GetAwaiter().GetResult();
                if (!saved)
                {
                    e.Cancel = true;
                    return;
                }
            }
        }
        else if (!BeautifulMessageDialog.ShowConfirm(
                     "لديك تعديلات غير محفوظة.\nهل تريد الإغلاق بدون حفظ؟",
                     "إغلاق المصمم"))
        {
            e.Cancel = true;
            return;
        }

        _closePromptHandled = true;
    }
}
