namespace AlMuhasib.UI.Services.InvoiceDesign;

/// <summary>
/// Opens the invoice design studio as an independent fullscreen window
/// (gallery first, then the existing designer). Not tied to production print.
/// </summary>
public interface IInvoiceDesignStudioService
{
    void Open();
    void ShowGallery();
    void OpenDesigner(string templateId);
    void CloseStudio();
    void ForceClose();
    bool IsOpen { get; }
}
