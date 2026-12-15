using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AlMuhasib.UI.Models.InvoiceDesign;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AlMuhasib.UI.ViewModels.InvoiceDesign;

public partial class InvoiceTemplateCardViewModel : ObservableObject
{
    public InvoiceTemplateCardViewModel(InvoiceDesignTemplateInfo info, string? thumbnailPath)
    {
        Id = info.Id;
        Name = info.Name;
        Description = string.IsNullOrWhiteSpace(info.Description)
            ? "قالب تصميم فاتورة مبيعات"
            : info.Description;
        IsDefault = info.IsDefault;
        IsSystemDefault = info.IsSystemDefault;
        PaperLabel = info.PaperLabel;
        ModifiedAtDisplay = info.ModifiedAtDisplay;
        ElementCount = info.ElementCount;
        Thumbnail = LoadThumb(thumbnailPath);
    }

    public string Id { get; }
    public string Name { get; }
    public string Description { get; }
    public bool IsDefault { get; }
    public bool IsSystemDefault { get; }
    public string PaperLabel { get; }
    public string ModifiedAtDisplay { get; }
    public int ElementCount { get; }
    public ImageSource? Thumbnail { get; }

    public bool CanDelete => !(IsSystemDefault && IsDefault) || ElementCount >= 0;
    // Actual delete guard is in the store (last template). Card always offers delete UI.

    private static ImageSource? LoadThumb(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return null;

        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }
}
