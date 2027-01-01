using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Shared.Services;
using AlMuhasib.UI.Models.InvoiceDesign;
using AlMuhasib.UI.Services;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using WpfSize = System.Windows.Size;

namespace AlMuhasib.UI.Services.InvoiceDesign;

public sealed class InvoiceDesignLivePrintService
{
    private readonly IInvoiceDesignTemplateStore _store;

    public InvoiceDesignLivePrintService(IInvoiceDesignTemplateStore store)
    {
        _store = store;
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public static bool ShouldUseDesignedTemplate(InvoicePrintModel model)
    {
        PrintPreferences.Load();
        if (!SalesInvoicePrintSources.UsesDesignedTemplate)
            return false;
        if (!model.UseSalesCardLayout || model.IsGoldInvoice || model.IsCustomsDailyInvoice || model.IsCustomsTransportInvoice)
            return false;

        var title = model.Title ?? string.Empty;
        return title.Contains("مبيعات", StringComparison.Ordinal)
               || title.Contains("عرض سعر", StringComparison.Ordinal)
               || title.Contains("فاتورة تلف", StringComparison.Ordinal)
               || (title.Contains("نسخة مخزن", StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(model.SalesBarcode));
    }

    public bool TryPrint(InvoicePrintModel model)
    {
        var template = ResolveTemplate();
        if (template is null)
            return false;

        var page = BuildPrintPage(template, model);
        var pageSize = new WpfSize(template.Page.GetWidth(), Math.Max(template.Page.GetHeight(), page.Height));
        var doc = new FlowDocument
        {
            PageWidth = pageSize.Width,
            PageHeight = pageSize.Height,
            PagePadding = new Thickness(0),
            ColumnWidth = pageSize.Width,
            FlowDirection = FlowDirection.LeftToRight
        };
        doc.Blocks.Add(new BlockUIContainer(page) { Margin = new Thickness(0) });

        DocumentPrintHelper.PrintDocument(
            doc,
            string.IsNullOrWhiteSpace(model.Title) ? "فاتورة مبيعات" : model.Title,
            pageSize,
            PrintPreferences.PreferredPrinter,
            PrintPreferences.ShowPrintPreview);
        return true;
    }

    public string? TryExportPdf(InvoicePrintModel model)
    {
        var template = ResolveTemplate();
        if (template is null)
            return null;

        var page = BuildPrintPage(template, model);
        page.Measure(new WpfSize(page.Width, page.Height));
        page.Arrange(new Rect(0, 0, page.Width, page.Height));
        page.UpdateLayout();

        var dpi = 144.0;
        var pixelW = Math.Max(1, (int)Math.Ceiling(page.Width * dpi / 96.0));
        var pixelH = Math.Max(1, (int)Math.Ceiling(page.Height * dpi / 96.0));
        var bitmap = new RenderTargetBitmap(pixelW, pixelH, dpi, dpi, PixelFormats.Pbgra32);
        bitmap.Render(page);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        var png = ms.ToArray();

        var pdf = Document.Create(container =>
        {
            container.Page(p =>
            {
                p.Size((float)page.Width, (float)page.Height);
                p.Margin(0);
                p.Content().Image(png).FitArea();
            });
        }).GeneratePdf();

        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "AlMuhasib",
            "WhatsApp");
        Directory.CreateDirectory(folder);
        var baseName = Sanitize($"فاتورة_{model.InvoiceNumber}");
        var path = Path.Combine(folder, $"{baseName}.pdf");
        if (File.Exists(path))
            path = Path.Combine(folder, $"{baseName}_{DateTime.Now:HHmmss}.pdf");
        File.WriteAllBytes(path, pdf);
        return path;
    }

    private InvoiceDesignTemplate? ResolveTemplate()
    {
        var id = PrintPreferences.DesignedSalesInvoiceTemplateId;
        var template = !string.IsNullOrWhiteSpace(id) ? _store.Load(id) : null;
        template ??= _store.GetDefault();
        if (template is null)
            return null;

        if (template.BrandingMode == InvoiceDesignBrandingMode.UsePrintSettings)
            PrintBrandingDesignBridge.ApplyBrandingBands(template);
        else
            PrintBrandingDesignBridge.StripBrandingBands(template);

        return template;
    }

    private static FrameworkElement BuildPrintPage(InvoiceDesignTemplate template, InvoicePrintModel model)
    {
        var bound = InvoiceDesignDataBinder.Bind(template, model);
        var canvas = InvoiceDesignVisualFactory.BuildPage(bound, model);
        var pageH = template.Page.GetHeight();
        FrameworkElement content = canvas;
        if (canvas.Height > pageH + 1)
        {
            var scale = pageH / canvas.Height;
            canvas.LayoutTransform = new ScaleTransform(scale, scale);
        }
        else
        {
            canvas.Height = pageH;
        }

        return new Border
        {
            Width = template.Page.GetWidth(),
            Height = pageH,
            Background = Brushes.White,
            FlowDirection = FlowDirection.LeftToRight,
            Child = content
        };
    }

    private static string Sanitize(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return string.IsNullOrWhiteSpace(name) ? "فاتورة" : name;
    }
}
