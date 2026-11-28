using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using AlMuhasib.Shared.Services.PrintPreview;

namespace AlMuhasib.Shared.Services;

/// <summary>
/// Entry point for printing FlowDocuments with Chrome-like in-app preview.
/// Report builders stay unchanged — only the preview shell is replaced.
/// </summary>
public static class DocumentPrintHelper
{
    private const double DefaultPageWidth = 793.7;  // A4 @ 96 DPI
    private const double DefaultPageHeight = 1122.5;

    public static void PrintWithPreview(FlowDocument document, string jobName, Size? pageSize = null, int defaultCopies = 1)
    {
        var size = pageSize ?? new Size(DefaultPageWidth, DefaultPageHeight);
        ApplyPageLayout(document, size);

        var preview = new PrintPreviewWindow(document, jobName, defaultCopies);
        preview.ShowDialog();
    }

    /// <summary>
    /// Prints with optional preview and preferred printer. When preview is off, prints directly.
    /// </summary>
    public static void PrintDocument(
        FlowDocument document,
        string jobName,
        Size? pageSize = null,
        string? preferredPrinter = null,
        bool showPreview = true,
        int defaultCopies = 1)
    {
        var size = pageSize ?? new Size(DefaultPageWidth, DefaultPageHeight);
        ApplyPageLayout(document, size);

        if (showPreview)
        {
            var preview = new PrintPreviewWindow(document, jobName, defaultCopies);
            preview.ShowDialog();
            return;
        }

        PrintDirect(document, jobName, size, preferredPrinter, defaultCopies);
    }

    private static void PrintDirect(
        FlowDocument document,
        string jobName,
        Size pageSize,
        string? preferredPrinter,
        int copies)
    {
        var printDialog = new PrintDialog();
        try
        {
            var server = new LocalPrintServer();
            PrintQueue? queue = null;
            if (!string.IsNullOrWhiteSpace(preferredPrinter))
            {
                queue = server.GetPrintQueues()
                    .FirstOrDefault(q => q.FullName.Equals(preferredPrinter, StringComparison.OrdinalIgnoreCase)
                                         || q.Name.Equals(preferredPrinter, StringComparison.OrdinalIgnoreCase));
            }

            // Direct print: preferred printer, otherwise Windows default — never show a dialog.
            printDialog.PrintQueue = queue ?? server.DefaultPrintQueue;
        }
        catch
        {
            // Keep PrintDialog's default queue if LocalPrintServer is unavailable.
        }

        var printableSize = new Size(printDialog.PrintableAreaWidth, printDialog.PrintableAreaHeight);
        // Prefer configured receipt width when the printer reports a wider area (common for thermal).
        var effectiveWidth = pageSize.Width > 0 && pageSize.Width < printableSize.Width
            ? pageSize.Width
            : printableSize.Width;
        var effectiveHeight = printableSize.Height > 0 ? printableSize.Height : pageSize.Height;
        var effectiveSize = new Size(effectiveWidth, effectiveHeight);
        ApplyPageLayout(document, effectiveSize);

        var paginator = ((IDocumentPaginatorSource)document).DocumentPaginator;
        paginator.PageSize = effectiveSize;

        try
        {
            printDialog.PrintTicket.CopyCount = Math.Max(1, copies);
            printDialog.PrintDocument(paginator, jobName);
        }
        catch
        {
            for (var i = 0; i < Math.Max(1, copies); i++)
                printDialog.PrintDocument(paginator, jobName);
        }
    }

    internal static void ApplyPageLayout(FlowDocument document, Size pageSize)
    {
        document.PageWidth = pageSize.Width;
        document.PageHeight = pageSize.Height;
        PrintBrandingFlowDocumentHelper.SyncBrandingToPageWidth(document, pageSize.Width);

        var pad = document.PagePadding;
        document.ColumnWidth = Math.Max(1, pageSize.Width - pad.Left - pad.Right);
        FitDocumentContentToPage(document);
    }

    /// <summary>
    /// Card-style reports often bake fixed widths for the original page size.
    /// When switching to a narrower page (e.g. landscape → portrait), scale oversized
    /// BlockUIContainer roots so RTL content is not clipped on the left.
    /// </summary>
    internal static void FitDocumentContentToPage(FlowDocument document)
    {
        if (document.PageWidth <= 0)
            return;

        var pad = document.PagePadding;
        var available = Math.Max(1, document.PageWidth - pad.Left - pad.Right);
        document.ColumnWidth = available;

        foreach (var block in document.Blocks)
            FitBlock(block, available);
    }

    private static void FitBlock(Block block, double available)
    {
        switch (block)
        {
            case BlockUIContainer { Child: FrameworkElement fe }:
                FitElement(fe, available);
                break;
            case Section section:
                foreach (var child in section.Blocks)
                    FitBlock(child, available);
                break;
            case List list:
                foreach (var item in list.ListItems)
                {
                    foreach (var child in item.Blocks)
                        FitBlock(child, available);
                }
                break;
            case Table table:
                FitTableColumns(table, available);
                break;
        }
    }

    /// <summary>
    /// FlowDocument Table columns are absolute GridLengths baked at build time (often landscape).
    /// Rescale them to the current column width so portrait does not clip half the grid.
    /// </summary>
    private static void FitTableColumns(Table table, double available)
    {
        if (table.Columns.Count == 0 || available <= 1)
            return;

        // Remember original absolute widths so portrait↔landscape does not compound shrink/grow.
        if (table.Tag is not double[] originals || originals.Length != table.Columns.Count)
        {
            originals = new double[table.Columns.Count];
            for (var i = 0; i < table.Columns.Count; i++)
            {
                var w = table.Columns[i].Width;
                originals[i] = w.IsAbsolute ? w.Value : (available / table.Columns.Count);
            }

            table.Tag = originals;
        }

        var sum = originals.Sum();
        if (sum <= 1)
            return;

        var scale = Math.Min(1.0, available / sum);
        for (var i = 0; i < table.Columns.Count; i++)
            table.Columns[i].Width = new GridLength(Math.Max(8, originals[i] * scale));
    }

    private static void FitElement(FrameworkElement element, double available)
    {
        // Clear previous fit so we re-measure against natural size.
        if (element.LayoutTransform is ScaleTransform)
            element.LayoutTransform = Transform.Identity;

        var natural = 0.0;
        if (!double.IsNaN(element.Width) && !double.IsInfinity(element.Width) && element.Width > 0)
            natural = element.Width;
        else
        {
            element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            natural = element.DesiredSize.Width;
        }

        if (natural > available + 0.5 && natural > 1)
        {
            var scale = available / natural;
            element.LayoutTransform = new ScaleTransform(scale, scale);
        }
    }
}
