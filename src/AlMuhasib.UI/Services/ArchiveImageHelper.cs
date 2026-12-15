using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AlMuhasib.UI.Services;

public static class ArchiveImageHelper
{
    public static string FormatSize(long bytes)
    {
        if (bytes < 1024)
            return $"{bytes} بايت";
        if (bytes < 1024 * 1024)
            return $"{bytes / 1024d:0.#} ك.ب";
        return $"{bytes / 1024d / 1024d:0.##} م.ب";
    }

    public static ImageSource? LoadThumbnail(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return null;

        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 320;
            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }

    public static byte[]? CreateJpegThumbnail(string path)
    {
        var source = LoadThumbnail(path) as BitmapSource;
        if (source is null)
            return null;

        try
        {
            var encoder = new JpegBitmapEncoder { QualityLevel = 75 };
            encoder.Frames.Add(BitmapFrame.Create(source));
            using var stream = new MemoryStream();
            encoder.Save(stream);
            return stream.ToArray();
        }
        catch
        {
            return null;
        }
    }

    public static string? TrySaveClipboardImage()
    {
        if (!Clipboard.ContainsImage())
            return null;

        var image = Clipboard.GetImage();
        if (image is null)
            return null;

        var path = Path.Combine(Path.GetTempPath(), $"almuhasib-clip-{Guid.NewGuid():N}.jpg");
        var encoder = new JpegBitmapEncoder { QualityLevel = 90 };
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = File.Create(path);
        encoder.Save(stream);
        return path;
    }
}
