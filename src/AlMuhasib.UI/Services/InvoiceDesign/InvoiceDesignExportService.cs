using System.IO;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AlMuhasib.UI.Models.InvoiceDesign;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using WpfColor = System.Windows.Media.Color;
using WpfColorConverter = System.Windows.Media.ColorConverter;
using WpfImage = System.Windows.Controls.Image;
using WpfSize = System.Windows.Size;

namespace AlMuhasib.UI.Services.InvoiceDesign;

/// <summary>
/// Preview PDF / test-print for the invoice designer only.
/// Does not touch the production sales-invoice print pipeline.
/// </summary>
public sealed class InvoiceDesignExportService
{
    public InvoiceDesignExportService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public byte[] ExportPdf(InvoiceDesignTemplate template, bool useDummyData = true)
    {
        ArgumentNullException.ThrowIfNull(template);

        var pageWidth = (float)template.Page.GetWidth();
        var pageHeight = (float)template.Page.GetHeight();
        var bg = ParseQuestColor(template.Page.PageBackground, "#FFFFFF");

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(pageWidth, pageHeight);
                page.Margin(0);
                page.PageColor(bg);

                page.Content().Layers(layers =>
                {
                    layers.PrimaryLayer().Element(_ => { });
                    foreach (var el in template.Elements.OrderBy(e => e.ZIndex))
                    {
                        layers.Layer().Element(e => RenderElement(e, el, useDummyData));
                    }
                });
            });
        });

        return document.GeneratePdf();
    }

    public void SavePdf(InvoiceDesignTemplate template, string filePath, bool useDummyData = true)
    {
        var bytes = ExportPdf(template, useDummyData);
        File.WriteAllBytes(filePath, bytes);
    }

    public bool TryPrint(FrameworkElement visual, string? jobName = null)
    {
        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true)
            return false;

        var capabilities = dialog.PrintQueue.GetPrintCapabilities(dialog.PrintTicket);
        var printable = capabilities.PageImageableArea;
        if (printable is null)
        {
            dialog.PrintVisual(visual, jobName ?? "معاينة قالب فاتورة");
            return true;
        }

        var scaleX = printable.ExtentWidth / Math.Max(1, visual.ActualWidth);
        var scaleY = printable.ExtentHeight / Math.Max(1, visual.ActualHeight);
        var scale = Math.Min(scaleX, scaleY);

        var wrapper = new Viewbox
        {
            Child = CloneVisualTree(visual),
            Width = visual.ActualWidth * scale,
            Height = visual.ActualHeight * scale,
            Stretch = Stretch.Uniform
        };
        wrapper.Measure(new WpfSize(printable.ExtentWidth, printable.ExtentHeight));
        wrapper.Arrange(new Rect(
            printable.OriginWidth,
            printable.OriginHeight,
            wrapper.DesiredSize.Width,
            wrapper.DesiredSize.Height));

        dialog.PrintVisual(wrapper, jobName ?? "معاينة قالب فاتورة");
        return true;
    }

    private static FrameworkElement CloneVisualTree(FrameworkElement source)
    {
        var bitmap = new RenderTargetBitmap(
            Math.Max(1, (int)source.ActualWidth),
            Math.Max(1, (int)source.ActualHeight),
            96, 96, PixelFormats.Pbgra32);
        bitmap.Render(source);
        return new WpfImage { Source = bitmap, Width = source.ActualWidth, Height = source.ActualHeight };
    }

    private static void RenderElement(IContainer container, DesignElement el, bool useDummyData)
    {
        var text = useDummyData
            ? DummyInvoicePreviewData.Resolve(el.FieldKey, el.Text)
            : el.Text;

        container
            .OffsetX((float)el.X)
            .OffsetY((float)el.Y)
            .Width((float)Math.Max(1, el.Width))
            .Height((float)Math.Max(1, el.Height))
            .Element(inner =>
            {
                switch (el.Type)
                {
                    case DesignElementType.ItemsTable:
                        RenderTable(inner, el, useDummyData);
                        break;

                    case DesignElementType.Line:
                    case DesignElementType.Separator:
                        inner.Background(ParseQuestColor(
                            el.Type == DesignElementType.Line ? el.StrokeColor : el.FillColor,
                            "#9E9E9E"));
                        break;

                    case DesignElementType.Rectangle:
                    case DesignElementType.Frame:
                    case DesignElementType.Ellipse:
                    {
                        var shape = inner.Border((float)el.StrokeThickness)
                            .BorderColor(ParseQuestColor(el.StrokeColor, "#9E9E9E"))
                            .Background(IsTransparent(el.FillColor) ? "#00000000" : ParseQuestColor(el.FillColor, "#00000000"));
                        if (el.Type != DesignElementType.Ellipse && !string.IsNullOrWhiteSpace(el.Text))
                        {
                            shape.Padding((float)el.Padding)
                                .AlignCenter().AlignMiddle()
                                .Text(useDummyData ? DummyInvoicePreviewData.Resolve(el.FieldKey, el.Text) : el.Text)
                                .FontSize((float)Math.Max(9, el.FontSize))
                                .FontColor(ParseQuestColor(el.Foreground, "#212121"))
                                .Bold();
                        }
                        break;
                    }

                    case DesignElementType.QrCode:
                    case DesignElementType.Barcode:
                        inner.Border(1).BorderColor("#9E9E9E")
                            .Background("#FFFFFF")
                            .AlignCenter().AlignMiddle()
                            .Text(text)
                            .FontSize(8)
                            .FontColor("#616161");
                        break;

                    case DesignElementType.Image:
                        if (!string.IsNullOrWhiteSpace(el.ImageData) && TryDecodeImage(el.ImageData, out var bytes))
                        {
                            inner.Image(bytes).FitArea();
                        }
                        else
                        {
                            inner.Border(1).BorderColor("#BDBDBD")
                                .Background("#FAFAFA")
                                .AlignCenter().AlignMiddle()
                                .Text(el.Name)
                                .FontSize(9)
                                .FontColor("#757575");
                        }
                        break;

                    default:
                        var block = inner;
                        if (!IsTransparent(el.Background))
                            block = block.Background(ParseQuestColor(el.Background, "#FFFFFF"));
                        if (el.BorderThickness > 0 && !IsTransparent(el.BorderColor))
                            block = block.Border((float)el.BorderThickness).BorderColor(ParseQuestColor(el.BorderColor, "#9E9E9E"));

                        block = block.Padding((float)el.Padding).AlignMiddle();
                        block = el.TextAlignment switch
                        {
                            DesignTextAlignment.Center => block.AlignCenter(),
                            DesignTextAlignment.Left => block.AlignLeft(),
                            _ => block.AlignRight()
                        };

                        var style = block.Text(text)
                            .FontFamily(el.FontFamily)
                            .FontSize((float)el.FontSize)
                            .FontColor(ParseQuestColor(el.Foreground, "#212121"));
                        if (el.IsBold)
                            style = style.Bold();
                        if (el.IsItalic)
                            style.Italic();
                        break;
                }
            });
    }

    private static void RenderTable(IContainer container, DesignElement el, bool useDummyData)
    {
        var columns = el.Columns.Where(c => c.IsVisible).ToList();
        if (columns.Count == 0)
            columns = DesignElementFactory.CreateDefaultColumns();

        container.Table(table =>
        {
            table.ColumnsDefinition(cols =>
            {
                foreach (var col in columns)
                    cols.RelativeColumn((float)Math.Max(1, col.Width));
            });

            if (el.ShowTableHeader)
            {
                table.Header(header =>
                {
                    foreach (var col in columns)
                    {
                        header.Cell()
                            .Background(ParseQuestColor(el.HeaderBackground, "#1565C0"))
                            .Padding(4)
                            .AlignCenter()
                            .Text(col.Header)
                            .FontSize((float)el.HeaderFontSize)
                            .FontColor(ParseQuestColor(el.HeaderForeground, "#FFFFFF"))
                            .Bold();
                    }
                });
            }

            var rows = useDummyData
                ? DummyInvoicePreviewData.Lines.ToList()
                : Enumerable.Range(0, Math.Max(1, el.PreviewRowCount))
                    .Select(i => new DummyInvoicePreviewData.DummyLineItem($"صنف {i + 1}", "قطعة", "1", "0", "0", "0"))
                    .ToList();

            for (var r = 0; r < rows.Count; r++)
            {
                var row = rows[r];
                var bg = r % 2 == 0
                    ? ParseQuestColor(el.RowBackground, "#FFFFFF")
                    : ParseQuestColor(el.AlternatingRowBackground, "#E3F2FD");

                foreach (var col in columns)
                {
                    var cellText = col.FieldKey switch
                    {
                        "Number" => (r + 1).ToString(),
                        "Description" => row.Description,
                        "Unit" => row.Unit,
                        "Quantity" => row.Quantity,
                        "Price" => row.Price,
                        "Discount" => row.Discount,
                        "LineTotal" => row.LineTotal,
                        _ => "—"
                    };

                    table.Cell()
                        .Background(bg)
                        .BorderBottom((float)el.TableBorderThickness)
                        .BorderColor(ParseQuestColor(el.TableBorderColor, "#90CAF9"))
                        .Padding(3)
                        .AlignCenter()
                        .Text(cellText)
                        .FontSize((float)el.CellFontSize);
                }
            }
        });
    }

    private static bool TryDecodeImage(string data, out byte[] bytes)
    {
        bytes = [];
        try
        {
            var payload = data.Contains(',') ? data[(data.IndexOf(',') + 1)..] : data;
            bytes = Convert.FromBase64String(payload);
            return bytes.Length > 0;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsTransparent(string? color) =>
        string.IsNullOrWhiteSpace(color) ||
        color.Equals("Transparent", StringComparison.OrdinalIgnoreCase) ||
        color.Equals("#00000000", StringComparison.OrdinalIgnoreCase);

    private static string ParseQuestColor(string? hex, string fallback)
    {
        if (IsTransparent(hex))
            return "#00000000";

        try
        {
            var c = (WpfColor)WpfColorConverter.ConvertFromString(hex!)!;
            return $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        }
        catch
        {
            return fallback;
        }
    }
}
