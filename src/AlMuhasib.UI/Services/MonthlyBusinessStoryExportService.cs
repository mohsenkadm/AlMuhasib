using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AlMuhasib.Core.Models.MonthlyBusinessStory;
using AlMuhasib.UI.Helpers;
using Microsoft.Win32;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace AlMuhasib.UI.Services;

/// <summary>بيانات ملخص PDF لقصة النشاط.</summary>
public sealed class MonthlyBusinessStoryPdfInput
{
    public string CompanyName { get; init; } = string.Empty;
    public byte[]? LogoBytes { get; init; }
    public string Title { get; init; } = string.Empty;
    public StoryPeriodKind PeriodKind { get; init; }
    public DateTime From { get; init; }
    public DateTime To { get; init; }
    public IReadOnlyList<StorySlide> Slides { get; init; } = [];
}

/// <summary>تصدير قصة النشاط إلى صورة PNG أو ملخص PDF (RTL / عربي).</summary>
public sealed class MonthlyBusinessStoryExportService
{
    private const string AccentColor = "#1565C0";
    private const string MutedColor = "#757575";

    public MonthlyBusinessStoryExportService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    // ───────────────────────── PNG ─────────────────────────

    /// <summary>يرسم عنصراً إلى PNG بدقة عالية (192 DPI افتراضياً).</summary>
    public byte[] RenderPng(FrameworkElement visual, double dpi = 192)
    {
        ArgumentNullException.ThrowIfNull(visual);

        visual.UpdateLayout();
        var width = visual.ActualWidth;
        var height = visual.ActualHeight;
        if (width < 1 || height < 1)
            throw new InvalidOperationException("لا يوجد محتوى للتصدير.");

        var scale = dpi / 96d;
        var bitmap = new RenderTargetBitmap(
            (int)Math.Ceiling(width * scale),
            (int)Math.Ceiling(height * scale),
            dpi, dpi, PixelFormats.Pbgra32);

        // VisualBrush يتجاهل موضع العنصر داخل النافذة فنحصل على صورة مقتطعة بدقة.
        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen())
        {
            context.DrawRectangle(new VisualBrush(visual), null, new Rect(0, 0, width, height));
        }

        bitmap.Render(drawing);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    // ───────────────────────── PDF ─────────────────────────

    public byte[] BuildPdf(MonthlyBusinessStoryPdfInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(32);
                page.PageColor(QuestPDF.Helpers.Colors.White);
                page.ContentFromRightToLeft();
                page.DefaultTextStyle(x => x.FontFamily("Arial").FontSize(11).FontColor("#212121"));

                page.Header().Element(header => ComposeHeader(header, input));
                page.Content().PaddingVertical(14).Column(column =>
                {
                    column.Spacing(14);
                    foreach (var slide in input.Slides)
                        ComposeSlide(column, slide);
                });
                page.Footer().AlignCenter().Text(text =>
                {
                    text.DefaultTextStyle(x => x.FontSize(9).FontColor(MutedColor));
                    text.Span($"{input.CompanyName} — ");
                    text.CurrentPageNumber();
                    text.Span(" / ");
                    text.TotalPages();
                });
            });
        });

        return document.GeneratePdf();
    }

    private static void ComposeHeader(IContainer container, MonthlyBusinessStoryPdfInput input)
    {
        container.PaddingBottom(10).BorderBottom(2).BorderColor(AccentColor).Row(row =>
        {
            if (input.LogoBytes is { Length: > 0 } logo)
                row.ConstantItem(64).Height(56).Image(logo).FitArea();

            row.RelativeItem().PaddingHorizontal(10).Column(col =>
            {
                col.Item().Text(string.IsNullOrWhiteSpace(input.CompanyName) ? "قصة النشاط" : input.CompanyName)
                    .FontSize(18).Bold().FontColor(AccentColor);
                col.Item().Text(input.Title).FontSize(14).SemiBold();
                col.Item().Text(StoryFormat.DateRange(input.From, input.To)).FontSize(10).FontColor(MutedColor);
            });
        });
    }

    private static void ComposeSlide(ColumnDescriptor column, StorySlide slide)
    {
        switch (slide)
        {
            case TotalSalesSlide s:
                Section(column, "إجمالي المبيعات", rows =>
                {
                    Row(rows, "صافي المبيعات", StoryFormat.Iqd(s.NetSalesIqd), true);
                    if (s.HasUsd)
                        Row(rows, "صافي المبيعات بالدولار", StoryFormat.Usd(s.NetSalesUsd));
                    Row(rows, "الفترة السابقة", StoryFormat.Iqd(s.PreviousNetSalesIqd));
                    if (s.ChangePercent is not null)
                        Row(rows, "التغيّر", StoryFormat.Percent(s.ChangePercent));
                    Row(rows, "عدد الفواتير", StoryFormat.Number(s.InvoiceCount));
                });
                break;

            case DailySalesSlide s:
                Section(column, "المبيعات اليومية", rows =>
                {
                    if (s.BestDay is { } best)
                        Row(rows, "أفضل يوم", $"{StoryFormat.Date(best)} — {StoryFormat.Iqd(s.BestAmount)}", true);
                    if (s.Daily.Count > 0)
                    {
                        Row(rows, "متوسط المبيعات اليومية", StoryFormat.Iqd(Math.Round(s.Daily.Average(d => d.Amount))));
                        Row(rows, "عدد الأيام المسجّلة", StoryFormat.Number(s.Daily.Count));
                    }
                });
                break;

            case TopProductsSlide s:
                Section(column, "أفضل المنتجات", rows =>
                {
                    var rank = 1;
                    foreach (var p in s.Products)
                    {
                        Row(rows,
                            $"{rank++}. {p.Name}",
                            $"{StoryFormat.Iqd(p.Revenue)} ({StoryFormat.Percent(p.SharePercent, withSign: false)})");
                    }
                });
                break;

            case GoldenCustomerSlide s:
                Section(column, "العميل الذهبي", rows =>
                {
                    Row(rows, "العميل", s.Name, true);
                    Row(rows, "عدد الفواتير", StoryFormat.Number(s.InvoiceCount));
                    Row(rows, "إجمالي المشتريات", StoryFormat.Iqd(s.TotalPurchases));
                });
                break;

            case DebtsSlide s:
                Section(column, "مستحقات العملاء", rows =>
                {
                    Row(rows, "المستحقات الحالية", StoryFormat.Iqd(s.CurrentReceivables), true);
                    Row(rows, "المحصَّل خلال الفترة", StoryFormat.Iqd(s.CollectedInPeriod));
                    Row(rows, "المبيعات الآجلة", StoryFormat.Iqd(s.CreditSalesInPeriod));
                    if (s.ChangePercent is not null)
                        Row(rows, "التغيّر عن الفترة السابقة", StoryFormat.Percent(s.ChangePercent));
                    if (!string.IsNullOrWhiteSpace(s.PositiveMessage))
                        Row(rows, "ملاحظة", s.PositiveMessage);
                });
                break;

            case PurchasesSlide s:
                Section(column, "المشتريات", rows =>
                {
                    Row(rows, "إجمالي المشتريات", StoryFormat.Iqd(s.TotalPurchasesIqd), true);
                    if (s.HasUsd)
                        Row(rows, "بالدولار", StoryFormat.Usd(s.TotalPurchasesUsd));
                    Row(rows, "عدد الفواتير", StoryFormat.Number(s.InvoiceCount));
                    Row(rows, "متوسط الفاتورة", StoryFormat.Iqd(s.AverageInvoice));
                    foreach (var supplier in s.TopSuppliers.Take(3))
                        Row(rows, supplier.Name, StoryFormat.Iqd(supplier.Amount));
                });
                break;

            case ExpensesSlide s:
                Section(column, "المصروفات", rows =>
                {
                    Row(rows, "إجمالي المصروفات", StoryFormat.Iqd(s.TotalExpenses), true);
                    if (!string.IsNullOrWhiteSpace(s.TopExpenseType))
                        Row(rows, "أعلى بند", s.TopExpenseType);
                    foreach (var item in s.ByType.Take(5))
                        Row(rows, item.Name, $"{StoryFormat.Iqd(item.Amount)} ({StoryFormat.Percent(item.SharePercent, withSign: false)})");
                });
                break;

            case CashFlowSlide s:
                Section(column, "حركة الصندوق", rows =>
                {
                    Row(rows, "صافي التدفق", StoryFormat.Iqd(s.NetFlow), true);
                    Row(rows, "وارد", StoryFormat.Iqd(s.TotalIncoming));
                    Row(rows, "صادر", StoryFormat.Iqd(s.TotalOutgoing));
                    Row(rows, "الرصيد الحالي", StoryFormat.Iqd(s.CurrentBalance));
                });
                break;

            case PaymentMixSlide s:
                Section(column, "طرق الدفع", rows =>
                {
                    Row(rows, "نقدي", StoryFormat.Iqd(s.CashSales), true);
                    Row(rows, "آجل", StoryFormat.Iqd(s.CreditSales));
                    Row(rows, "أقساط", StoryFormat.Iqd(s.InstallmentSales));
                    foreach (var method in s.Methods.Take(5))
                        Row(rows, method.Name, $"{StoryFormat.Iqd(method.Amount)} ({StoryFormat.Percent(method.SharePercent, withSign: false)})");
                });
                break;

            case PeakHoursSlide s:
                Section(column, "أوقات الذروة", rows =>
                {
                    if (!string.IsNullOrWhiteSpace(s.BusiestHour))
                        Row(rows, "الأنشط", $"{s.BusiestHour} — {StoryFormat.Iqd(s.BusiestAmount)}", true);
                    foreach (var hour in s.Hours.Take(6))
                        Row(rows, hour.Name, StoryFormat.Iqd(hour.Amount));
                });
                break;

            case InventorySlide s:
                Section(column, "المخزون", rows =>
                {
                    if (s.IsHealthy)
                    {
                        Row(rows, "الحالة", "المخزون بصحة جيدة — لا توجد أصناف تحت الحد الأدنى");
                        return;
                    }

                    foreach (var item in s.Items.Take(10))
                    {
                        Row(rows,
                            item.IsCritical ? $"{item.Name} (حرج)" : item.Name,
                            $"{StoryFormat.Number(item.Qty)} / {StoryFormat.Number(item.MinQty)}");
                    }
                });
                break;

            case NetProfitSlide s:
                Section(column, "صافي الربح", rows =>
                {
                    Row(rows, "صافي الربح", StoryFormat.Iqd(s.NetProfit), true);
                    Row(rows, "هامش الربح", StoryFormat.Percent(s.ProfitMargin, withSign: false));
                    Row(rows, "الفترة السابقة", StoryFormat.Iqd(s.PreviousNetProfit));
                    if (s.ChangePercent is not null)
                        Row(rows, "التغيّر", StoryFormat.Percent(s.ChangePercent));
                    if (s.IsBestHistorical)
                        Row(rows, "إنجاز", "أفضل أداء تاريخي");
                });
                break;

            case ClosingSlide s:
                Section(column, "الخلاصة", rows =>
                {
                    Row(rows, "صافي المبيعات", StoryFormat.Iqd(s.NetSales), true);
                    Row(rows, "عدد الفواتير", StoryFormat.Number(s.InvoiceCount));
                    if (s.ActiveCustomersNullable is int customers)
                        Row(rows, "العملاء النشطون", StoryFormat.Number(customers));
                    if (s.CanViewProfit && s.NetProfitNullable is decimal profit)
                        Row(rows, "صافي الربح", StoryFormat.Iqd(profit));
                });
                break;
        }
    }

    private static void Section(ColumnDescriptor column, string title, Action<ColumnDescriptor> rows)
    {
        column.Item().ShowEntire().Border(1).BorderColor("#E0E6ED").Padding(12).Column(inner =>
        {
            inner.Spacing(6);
            inner.Item().Text(title).FontSize(13).Bold().FontColor(AccentColor);
            rows(inner);
        });
    }

    private static void Row(ColumnDescriptor column, string label, string value, bool emphasize = false)
    {
        column.Item().Row(row =>
        {
            row.RelativeItem().Text(label).FontColor(MutedColor);
            var text = row.RelativeItem().AlignLeft().Text(value);
            if (emphasize)
                text.Bold().FontSize(13);
            else
                text.SemiBold();
        });
    }

    // ───────────────────────── Files ─────────────────────────

    public string? PromptSavePath(string defaultFileName, string filter, string defaultExt)
    {
        var dialog = new SaveFileDialog
        {
            FileName = defaultFileName,
            Filter = filter,
            DefaultExt = defaultExt,
            AddExtension = true,
            OverwritePrompt = true
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public async Task SaveBytesAsync(string path, byte[] bytes, CancellationToken cancellationToken = default) =>
        await File.WriteAllBytesAsync(path, bytes, cancellationToken);
}
