using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AlMuhasib.UI.Models.InvoiceDesign;

namespace AlMuhasib.UI.Services.InvoiceDesign;

/// <summary>
/// Builds lightweight PNG thumbnails of invoice designs for the gallery cards.
/// Designer-only — does not touch production print.
/// </summary>
public sealed class InvoiceDesignThumbnailService
{
    private const double ThumbWidth = 320;
    private const double ThumbHeight = 420;

    public byte[] RenderPng(InvoiceDesignTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);

        var pageW = Math.Max(1, template.Page.GetWidth());
        var pageH = Math.Max(1, template.Page.GetHeight());
        var scale = Math.Min(ThumbWidth / pageW, ThumbHeight / pageH);

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, pageW, pageH));

            foreach (var el in template.Elements.OrderBy(e => e.ZIndex))
            {
                var rect = new Rect(el.X, el.Y, Math.Max(1, el.Width), Math.Max(1, el.Height));
                switch (el.Type)
                {
                    case DesignElementType.ItemsTable:
                        DrawTable(dc, el, rect);
                        break;
                    case DesignElementType.Line:
                    case DesignElementType.Separator:
                        dc.DrawRectangle(BrushFrom(el.Type == DesignElementType.Line ? el.StrokeColor : el.FillColor, "#90A4AE"),
                            null, rect);
                        break;
                    case DesignElementType.Rectangle:
                    case DesignElementType.Frame:
                    case DesignElementType.Ellipse:
                        DrawShape(dc, el, rect);
                        break;
                    case DesignElementType.Image:
                    case DesignElementType.QrCode:
                    case DesignElementType.Barcode:
                        dc.DrawRectangle(BrushFrom("#ECEFF1"), new Pen(BrushFrom("#B0BEC5"), 1), rect);
                        DrawAlignedText(dc, el.Name, rect, 9, "#78909C", false, DesignTextAlignment.Center);
                        break;
                    default:
                        var bg = IsTransparent(el.Background) ? null : BrushFrom(el.Background);
                        if (bg is not null)
                            dc.DrawRectangle(bg, null, rect);
                        var text = DummyInvoicePreviewData.Resolve(el.FieldKey, el.Text);
                        if (string.IsNullOrWhiteSpace(text))
                            text = el.Name;
                        DrawAlignedText(dc, text, rect, Math.Max(8, el.FontSize * 0.85),
                            string.IsNullOrWhiteSpace(el.Foreground) ? "#212121" : el.Foreground,
                            el.IsBold, el.TextAlignment);
                        break;
                }
            }

            // Soft page border
            dc.DrawRectangle(null, new Pen(BrushFrom("#CFD8DC"), 2), new Rect(0.5, 0.5, pageW - 1, pageH - 1));
        }

        var rtb = new RenderTargetBitmap(
            (int)ThumbWidth,
            (int)ThumbHeight,
            96, 96, PixelFormats.Pbgra32);

        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(BrushFrom("#ECEFF1"), null, new Rect(0, 0, ThumbWidth, ThumbHeight));
            var offsetX = (ThumbWidth - pageW * scale) / 2;
            var offsetY = (ThumbHeight - pageH * scale) / 2;
            dc.PushTransform(new TranslateTransform(offsetX, offsetY));
            dc.PushTransform(new ScaleTransform(scale, scale));
            dc.DrawDrawing(visual.Drawing);
            dc.Pop();
            dc.Pop();
        }
        rtb.Render(dv);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }

    private static void DrawTable(DrawingContext dc, DesignElement el, Rect rect)
    {
        var headerH = Math.Min(28, rect.Height * 0.18);
        dc.DrawRectangle(BrushFrom(el.HeaderBackground, "#E6EEF5"), null,
            new Rect(rect.X, rect.Y, rect.Width, headerH));
        DrawAlignedText(dc, "جدول البنود", new Rect(rect.X, rect.Y, rect.Width, headerH), 10,
            string.IsNullOrWhiteSpace(el.HeaderForeground) ? "#0B2C4A" : el.HeaderForeground, true,
            DesignTextAlignment.Center);

        var rowH = Math.Max(14, (rect.Height - headerH) / Math.Max(1, el.PreviewRowCount));
        for (var i = 0; i < Math.Min(5, el.PreviewRowCount); i++)
        {
            var y = rect.Y + headerH + i * rowH;
            var bg = i % 2 == 0
                ? BrushFrom(el.RowBackground, "#FFFFFF")
                : BrushFrom(el.AlternatingRowBackground, "#E3F2FD");
            dc.DrawRectangle(bg, null, new Rect(rect.X, y, rect.Width, rowH - 1));
        }
        dc.DrawRectangle(null, new Pen(BrushFrom(el.TableBorderColor, "#90CAF9"), 1), rect);
    }

    private static void DrawShape(DrawingContext dc, DesignElement el, Rect rect)
    {
        var fill = IsTransparent(el.FillColor) ? Brushes.Transparent : BrushFrom(el.FillColor);
        var pen = new Pen(BrushFrom(el.StrokeColor, "#1565C0"), Math.Max(1, el.StrokeThickness));
        if (el.Type == DesignElementType.Ellipse)
            dc.DrawEllipse(fill, pen, new Point(rect.X + rect.Width / 2, rect.Y + rect.Height / 2),
                rect.Width / 2, rect.Height / 2);
        else
            dc.DrawRoundedRectangle(fill, pen, rect, el.CornerRadius, el.CornerRadius);
    }

    private static void DrawAlignedText(
        DrawingContext dc, string text, Rect rect, double fontSize, string color, bool bold,
        DesignTextAlignment align)
    {
        var ft = new FormattedText(
            text,
            CultureInfo.GetCultureInfo("ar-IQ"),
            FlowDirection.RightToLeft,
            new Typeface(new FontFamily("Cairo"), FontStyles.Normal,
                bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
            fontSize,
            BrushFrom(color),
            1.25);

        ft.MaxTextWidth = Math.Max(1, rect.Width - 4);
        ft.MaxTextHeight = Math.Max(1, rect.Height);
        ft.Trimming = TextTrimming.CharacterEllipsis;

        var textWidth = Math.Min(ft.Width, ft.MaxTextWidth);
        var x = align switch
        {
            DesignTextAlignment.Left => rect.X + 2,
            DesignTextAlignment.Center => rect.X + Math.Max(2, (rect.Width - textWidth) / 2),
            _ => rect.Right - textWidth - 2
        };
        var y = rect.Y + Math.Max(0, (rect.Height - ft.Height) / 2);
        dc.DrawText(ft, new Point(x, y));
    }

    private static Brush BrushFrom(string? hex, string fallback = "#212121")
    {
        try
        {
            var c = (Color)ColorConverter.ConvertFromString(
                string.IsNullOrWhiteSpace(hex) || IsTransparent(hex) ? fallback : hex)!;
            return new SolidColorBrush(c);
        }
        catch
        {
            return new SolidColorBrush(Colors.Gray);
        }
    }

    private static bool IsTransparent(string? color) =>
        string.IsNullOrWhiteSpace(color) ||
        color.Equals("Transparent", StringComparison.OrdinalIgnoreCase) ||
        color.Equals("#00000000", StringComparison.OrdinalIgnoreCase);
}
