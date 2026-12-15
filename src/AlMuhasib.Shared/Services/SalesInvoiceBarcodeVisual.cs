using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ZXing;
using ZXing.Common;

namespace AlMuhasib.Shared.Services;

/// <summary>
/// يرسم باركود Code 128 أسود على خلفية بيضاء بهامش هادئ، حتى يقرأه الماسح من الورق.
/// </summary>
public static class SalesInvoiceBarcodeVisual
{
    public static Block? CreateBlock(
        string? code,
        double width,
        double barHeight,
        Thickness margin,
        double? alignToLeftWithin = null)
    {
        var element = CreateElement(code, width, barHeight);
        if (element is null)
            return null;

        if (alignToLeftWithin is > 0)
        {
            var host = new Grid
            {
                Width = alignToLeftWithin.Value,
                FlowDirection = FlowDirection.LeftToRight,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            element.HorizontalAlignment = HorizontalAlignment.Left;
            element.VerticalAlignment = VerticalAlignment.Top;
            host.Children.Add(element);
            element = host;
        }

        return new BlockUIContainer(element) { Margin = margin };
    }

    public static byte[]? CreatePng(string? code, int width, int height)
    {
        var bitmap = CreateBitmap(code, width, height);
        if (bitmap is null)
            return null;

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    public static FrameworkElement? CreateElement(string? code, double width, double barHeight)
    {
        var payload = code?.Trim();
        if (string.IsNullOrEmpty(payload))
            return null;

        var bitmap = CreateBitmap(payload, Math.Max(180, (int)Math.Ceiling(width * 3)), Math.Max(48, (int)Math.Ceiling(barHeight * 3)));
        if (bitmap is null)
            return null;

        var image = new Image
        {
            Source = bitmap,
            Width = Math.Max(72, width),
            Height = Math.Max(28, barHeight),
            Stretch = Stretch.Uniform,
            SnapsToDevicePixels = true,
            UseLayoutRounding = true,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top
        };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
        RenderOptions.SetEdgeMode(image, EdgeMode.Aliased);
        return image;
    }

    private static BitmapSource? CreateBitmap(string? code, int width, int height)
    {
        var payload = code?.Trim();
        if (string.IsNullOrEmpty(payload))
            return null;

        try
        {
            var writer = new BarcodeWriterPixelData
            {
                Format = BarcodeFormat.CODE_128,
                Options = new EncodingOptions
                {
                    Width = Math.Max(width, 240),
                    Height = Math.Max(height, 80),
                    Margin = 16,
                    PureBarcode = true
                }
            };

            var pixelData = writer.Write(payload);
            var bitmap = new WriteableBitmap(
                pixelData.Width,
                pixelData.Height,
                96,
                96,
                PixelFormats.Bgra32,
                null);
            bitmap.WritePixels(
                new Int32Rect(0, 0, pixelData.Width, pixelData.Height),
                pixelData.Pixels,
                pixelData.Width * 4,
                0);
            bitmap.Freeze();
            return bitmap;
        }
        catch
        {
            return null;
        }
    }
}
