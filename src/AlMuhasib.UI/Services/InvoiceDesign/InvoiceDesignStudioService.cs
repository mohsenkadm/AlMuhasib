using System.Windows;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.ViewModels.InvoiceDesign;
using AlMuhasib.UI.Views.InvoiceDesign;
using Microsoft.Extensions.DependencyInjection;

namespace AlMuhasib.UI.Services.InvoiceDesign;

public sealed class InvoiceDesignStudioService : IInvoiceDesignStudioService
{
    private readonly IServiceProvider _services;
    private InvoiceDesignStudioWindow? _window;
    private InvoiceTemplateGalleryViewModel? _galleryVm;

    public InvoiceDesignStudioService(IServiceProvider services)
    {
        _services = services;
    }

    public bool IsOpen => _window is { IsLoaded: true };

    public void Open()
    {
        EnsureWindow();
        ShowGallery();
        _window!.Show();
        if (_window.WindowState == WindowState.Minimized)
            _window.WindowState = WindowState.Maximized;
        _window.Activate();
        _window.WindowState = WindowState.Maximized;
    }

    public void ShowGallery()
    {
        EnsureWindow();

        if (_window!.ActiveDesigner is { HasUnsavedChanges: true } designer)
        {
            if (!designer.ConfirmDiscardIfDirty())
                return;
            designer.MarkChangesHandled();
        }

        _galleryVm ??= new InvoiceTemplateGalleryViewModel(
            _services.GetRequiredService<IInvoiceDesignTemplateStore>(),
            this);
        _galleryVm.Refresh();

        var view = new InvoiceTemplateGalleryView { DataContext = _galleryVm };
        _window.ShowGallery(view);
    }

    public void OpenDesigner(string templateId)
    {
        EnsureWindow();

        var store = _services.GetRequiredService<IInvoiceDesignTemplateStore>();
        var template = store.Load(templateId);
        if (template is null)
        {
            BeautifulMessageDialog.ShowError("تعذر تحميل القالب المحدد.");
            return;
        }

        var designerVm = _services.GetRequiredService<InvoiceTemplateDesignerViewModel>();
        designerVm.AttachStudio(this);
        designerVm.LoadTemplate(template);

        var view = new InvoiceTemplateDesignerView { DataContext = designerVm };
        _window!.ShowDesigner(view, designerVm);
        _window.Show();
        _window.Activate();
        _window.WindowState = WindowState.Maximized;
    }

    public void CloseStudio()
    {
        if (_window is null)
            return;

        if (_window.ActiveDesigner is { HasUnsavedChanges: true } designer)
        {
            if (!designer.ConfirmDiscardIfDirty())
                return;
        }

        _window.ForceClose();
    }

    public void ForceClose()
    {
        try
        {
            _window?.ForceClose();
        }
        catch
        {
            // ignored on shutdown
        }
        finally
        {
            _window = null;
            _galleryVm = null;
        }
    }

    private void EnsureWindow()
    {
        if (_window is not null)
            return;

        _window = new InvoiceDesignStudioWindow
        {
            Owner = Application.Current?.MainWindow
        };
        _window.Closed += (_, _) =>
        {
            _window = null;
            _galleryVm = null;
        };
    }
}
