using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using AlMuhasib.Core.Interfaces.Services;

namespace AlMuhasib.Shared.Services;

/// <summary>
/// طباعة التقرير اليومي بنفس بطاقات فاتورة المبيعات — بدون توقيع/اعتماد.
/// </summary>
public static class DailyOperationsReportDocumentBuilder
{
    private static readonly FontFamily Font = new("Segoe UI, Tahoma, Arial");
    private static readonly SolidColorBrush Navy = Brush(0x0E, 0x4D, 0x8B);
    private static readonly SolidColorBrush NavyText = Brush(0x0B, 0x2C, 0x4A);
    private static readonly SolidColorBrush Ink = Brush(0x1A, 0x1A, 0x1A);
    private static readonly SolidColorBrush CardFill = Brush(0xF7, 0xFB, 0xFE);
    private static readonly SolidColorBrush HeaderFill = Brush(0xE6, 0xEE, 0xF5);
    private static readonly SolidColorBrush AltRow = Brush(0xF4, 0xF7, 0xFB);
    private static readonly SolidColorBrush Line = Brush(0x8A, 0x9B, 0xAD);
    private static readonly SolidColorBrush HeaderLine = Brush(0x3D, 0x6F, 0x9A);
    private static readonly SolidColorBrush TotalFill = Brush(0xE7, 0xF1, 0xFA);
    private const double LineWidth = 1.15;

    public static FlowDocument Build(DailyOperationsReportPrintModel model)
    {
        var pageSize = InvoicePaperSizes.GetPageSize(InvoicePaperSizes.A4Landscape);
        var scale = pageSize.Width / InvoicePaperSizes.ReferenceWidth;
        var baseFont = 10.2 * scale;
        var pagePadding = new Thickness(22 * scale, 14 * scale, 22 * scale, 14 * scale);
        var contentWidth = Math.Max(240, pageSize.Width - pagePadding.Left - pagePadding.Right - 4);

        var doc = new FlowDocument
        {
            FontFamily = Font, FontSize = baseFont, Foreground = Ink,
            FlowDirection = FlowDirection.RightToLeft,
            PageWidth = pageSize.Width, PageHeight = pageSize.Height,
            PagePadding = pagePadding, ColumnWidth = contentWidth
        };

        PrintBrandingFlowDocumentHelper.PrependBrandingHeader(doc);
        doc.Blocks.Add(Ui(BuildMasthead(model, contentWidth, scale), new Thickness(0, 2, 0, 10)));
        doc.Blocks.Add(Ui(BuildInfoCards(model, contentWidth, scale, baseFont), new Thickness(0, 0, 0, 10)));
        doc.Blocks.Add(Ui(BuildTotalPills(model, contentWidth, scale, baseFont), new Thickness(0, 0, 0, 8)));
        doc.Blocks.Add(new Paragraph(new Run(model.DetailTitle))
        {
            FontFamily = Font, FontSize = baseFont + 2, FontWeight = FontWeights.Bold, Foreground = NavyText,
            Margin = new Thickness(0, 2 * scale, 0, 4 * scale)
        });
        doc.Blocks.Add(BuildDetailTable(model, contentWidth, baseFont));
        PrintBrandingFlowDocumentHelper.AppendBrandingFooter(doc, systemLine: $"طُبع بتاريخ: {DateTime.Now:yyyy/MM/dd HH:mm}");
        return doc;
    }

    private static UIElement BuildMasthead(DailyOperationsReportPrintModel model, double contentWidth, double scale)
    {
        var root = new StackPanel { Width = contentWidth, FlowDirection = FlowDirection.RightToLeft };
        var row = new Grid { FlowDirection = FlowDirection.RightToLeft };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(168 * scale) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(168 * scale) });

        var badge = new Border
        {
            Background = Brushes.White, BorderBrush = Navy, BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(14 * scale), Padding = new Thickness(8 * scale),
            MinHeight = 64 * scale, VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                Children =
                {
                    Caption("الفترة", 10 * scale, NavyText),
                    Caption(model.From.ToString("yyyy/MM/dd"), 12.5 * scale, NavyText, FontWeights.Bold),
                    Caption(model.To.ToString("yyyy/MM/dd"), 12.5 * scale, NavyText, FontWeights.Bold)
                }
            }
        };
        Grid.SetColumn(badge, 0); row.Children.Add(badge);

        var center = new StackPanel
        {
            FlowDirection = FlowDirection.RightToLeft, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10 * scale, 0, 10 * scale, 0)
        };
        center.Children.Add(new TextBlock
        {
            Text = "التقرير اليومي", FontFamily = Font, FontSize = 22 * scale,
            FontWeight = FontWeights.Bold, Foreground = NavyText, TextAlignment = TextAlignment.Center
        });
        center.Children.Add(new Border
        {
            Background = TotalFill, BorderBrush = Navy, BorderThickness = new Thickness(1.4),
            CornerRadius = new CornerRadius(16 * scale),
            Padding = new Thickness(14 * scale, 5 * scale, 14 * scale, 5 * scale),
            Margin = new Thickness(0, 8 * scale, 0, 0), HorizontalAlignment = HorizontalAlignment.Center,
            Child = new TextBlock
            {
                Text = $"الصافي {model.NetAmountText}   ·   طُبع {DateTime.Now:yyyy/MM/dd HH:mm}",
                FontFamily = Font, FontSize = 12 * scale, FontWeight = FontWeights.SemiBold, Foreground = NavyText
            }
        });
        Grid.SetColumn(center, 1); row.Children.Add(center);
        root.Children.Add(row);
        root.Children.Add(new Border { Height = 2.4 * scale, Background = Navy, Margin = new Thickness(0, 10 * scale, 0, 0) });
        return root;
    }

    private static UIElement BuildInfoCards(DailyOperationsReportPrintModel model, double contentWidth, double scale, double baseFont)
    {
        var filters = new List<(string, string)>
        {
            ("من", model.From.ToString("yyyy/MM/dd")),
            ("إلى", model.To.ToString("yyyy/MM/dd")),
            ("القسم", model.DetailTitle)
        };
        var summary = new List<(string, string)>
        {
            ("مبيعات نقدية", $"{model.CashSalesText} ({model.CashSalesCountText})"),
            ("المصاريف", $"{model.ExpensesText} ({model.ExpenseCountText})"),
            ("مرجوعات المبيعات", $"{model.SalesReturnsText} ({model.SalesReturnCountText})"),
            ("مدفوعات الموردين", $"{model.SupplierPaymentsText} ({model.SupplierPaymentCountText})"),
            ("وصولات القبض", $"{model.ReceiptsText} ({model.ReceiptCountText})"),
            ("إيرادات أخرى", $"{model.OtherIncomeText} ({model.OtherIncomeCountText})"),
            ("الصافي", model.NetAmountText)
        };

        var grid = new Grid { Width = contentWidth, FlowDirection = FlowDirection.RightToLeft };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10 * scale) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var left = InfoCard("نطاق التقرير", filters, baseFont, scale);
        var right = InfoCard("ملخص الحركة", summary, baseFont, scale);
        Grid.SetColumn(left, 0); Grid.SetColumn(right, 2);
        grid.Children.Add(left); grid.Children.Add(right);
        return grid;
    }

    private static Border InfoCard(string title, IReadOnlyList<(string Label, string Value)> rows, double baseFont, double scale)
    {
        var stack = new StackPanel { FlowDirection = FlowDirection.LeftToRight };
        stack.Children.Add(new TextBlock
        {
            Text = title, FontFamily = Font, FontSize = baseFont + 1.2, FontWeight = FontWeights.Bold,
            Foreground = NavyText, TextAlignment = TextAlignment.Center, FlowDirection = FlowDirection.RightToLeft,
            Margin = new Thickness(0, 0, 0, 6)
        });
        stack.Children.Add(new Border { Height = 1.4 * scale, Background = Navy, Margin = new Thickness(20 * scale, 0, 20 * scale, 6) });
        foreach (var (label, value) in rows)
        {
            var line = new StackPanel
            {
                Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.LeftToRight,
                HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 1.5, 0, 1.5)
            };
            line.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(value) ? "—" : value, FontFamily = Font, FontSize = baseFont,
                FontWeight = FontWeights.SemiBold, Foreground = Ink, FlowDirection = FlowDirection.RightToLeft,
                TextAlignment = TextAlignment.Right, TextWrapping = TextWrapping.Wrap, MaxWidth = 280 * scale
            });
            line.Children.Add(new TextBlock
            {
                Text = $"{label}:", FontFamily = Font, FontSize = baseFont, FontWeight = FontWeights.SemiBold,
                Foreground = NavyText, FlowDirection = FlowDirection.RightToLeft, Margin = new Thickness(8, 0, 0, 0)
            });
            stack.Children.Add(line);
        }
        return new Border
        {
            CornerRadius = new CornerRadius(12 * scale), BorderBrush = Navy, BorderThickness = new Thickness(1.4),
            Background = CardFill, Padding = new Thickness(12 * scale, 8 * scale, 12 * scale, 8 * scale), Child = stack
        };
    }

    private static UIElement BuildTotalPills(DailyOperationsReportPrintModel model, double contentWidth, double scale, double baseFont)
    {
        var grid = new Grid { Width = contentWidth, FlowDirection = FlowDirection.RightToLeft };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10 * scale) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var cash = AmountPill("مبيعات نقدية", model.CashSalesText, scale, baseFont, false);
        var net = AmountPill("الصافي", model.NetAmountText, scale, baseFont, true);
        Grid.SetColumn(cash, 0); Grid.SetColumn(net, 2);
        grid.Children.Add(cash); grid.Children.Add(net);
        return grid;
    }

    private static Border AmountPill(string label, string value, double scale, double baseFont, bool filled)
    {
        var text = new TextBlock
        {
            FontFamily = Font, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap,
            FlowDirection = FlowDirection.RightToLeft, Foreground = NavyText
        };
        text.Inlines.Add(new Run(label + ": ") { FontWeight = FontWeights.SemiBold, FontSize = baseFont });
        text.Inlines.Add(new Run(value) { FontWeight = FontWeights.Bold, FontSize = baseFont + 1.5 });
        return new Border
        {
            CornerRadius = new CornerRadius(12 * scale), Background = filled ? TotalFill : Brushes.White,
            BorderBrush = Navy, BorderThickness = new Thickness(filled ? 1.3 : 1.6),
            Padding = new Thickness(12 * scale, 8 * scale, 12 * scale, 8 * scale), Child = text
        };
    }

    private static Table BuildDetailTable(DailyOperationsReportPrintModel model, double contentWidth, double font)
    {
        string[] titles;
        double[] weights;
        List<string[]> rows;
        int nameColumn;

        switch (model.DetailKind)
        {
            case DailyOperationsPrintDetailKind.Payment:
                titles = ["طريقة الدفع", "عدد الفواتير", "المبلغ", "النسبة %"];
                weights = [220d, 100d, 140d, 90d];
                nameColumn = 0;
                rows = model.PaymentRows.Select(r => new[]
                {
                    r.PaymentMethod, r.InvoiceCount.ToString("N0"), Money(r.Amount), $"{r.SharePercent:N1}"
                }).ToList();
                if (rows.Count == 0) rows.Add(["لا توجد بيانات", "", "", ""]);
                else rows.Add(["الإجمالي", model.PaymentRows.Sum(r => r.InvoiceCount).ToString("N0"), Money(model.PaymentRows.Sum(r => r.Amount)), ""]);
                break;
            case DailyOperationsPrintDetailKind.Category:
                titles = ["الصنف", "عدد البنود", "الكمية", "المبلغ", "النسبة %"];
                weights = [200d, 80d, 80d, 120d, 80d];
                nameColumn = 0;
                rows = model.CategoryRows.Select(r => new[]
                {
                    r.CategoryName, r.LineCount.ToString("N0"), Qty(r.Quantity), Money(r.Amount), $"{r.SharePercent:N1}"
                }).ToList();
                if (rows.Count == 0) rows.Add(["لا توجد بيانات", "", "", "", ""]);
                else rows.Add(["الإجمالي", model.CategoryRows.Sum(r => r.LineCount).ToString("N0"), Qty(model.CategoryRows.Sum(r => r.Quantity)), Money(model.CategoryRows.Sum(r => r.Amount)), ""]);
                break;
            case DailyOperationsPrintDetailKind.Product:
                titles = ["الترتيب", "المادة", "الصنف", "الكمية", "المبلغ", "النسبة %"];
                weights = [50d, 180d, 120d, 80d, 110d, 70d];
                nameColumn = 1;
                rows = model.ProductRows.Select(r => new[]
                {
                    r.Rank.ToString(), r.ProductName, r.CategoryName, Qty(r.Quantity), Money(r.Amount), $"{r.SharePercent:N1}"
                }).ToList();
                if (rows.Count == 0) rows.Add(["لا توجد بيانات", "", "", "", "", ""]);
                else rows.Add(["", "الإجمالي", "", Qty(model.ProductRows.Sum(r => r.Quantity)), Money(model.ProductRows.Sum(r => r.Amount)), ""]);
                break;
            case DailyOperationsPrintDetailKind.Branch:
                titles = ["الفرع", "مبيعات نقدية", "مصاريف", "مرتجعات", "مدفوعات", "قبض", "إيرادات أخرى", "الصافي"];
                weights = [140d, 90d, 80d, 80d, 80d, 80d, 90d, 90d];
                nameColumn = 0;
                rows = model.BranchRows.Select(r => new[]
                {
                    r.BranchName, Money(r.CashSales), Money(r.Expenses), Money(r.SalesReturns),
                    Money(r.SupplierPayments), Money(r.Receipts), Money(r.OtherIncome), Money(r.NetAmount)
                }).ToList();
                if (rows.Count == 0) rows.Add(["لا توجد بيانات", "", "", "", "", "", "", ""]);
                else rows.Add([
                    "الإجمالي",
                    Money(model.BranchRows.Sum(r => r.CashSales)),
                    Money(model.BranchRows.Sum(r => r.Expenses)),
                    Money(model.BranchRows.Sum(r => r.SalesReturns)),
                    Money(model.BranchRows.Sum(r => r.SupplierPayments)),
                    Money(model.BranchRows.Sum(r => r.Receipts)),
                    Money(model.BranchRows.Sum(r => r.OtherIncome)),
                    Money(model.BranchRows.Sum(r => r.NetAmount))
                ]);
                break;
            default:
                titles = ["المستخدم", "عدد الفواتير", "المبلغ", "النسبة %"];
                weights = [220d, 100d, 140d, 90d];
                nameColumn = 0;
                rows = model.UserRows.Select(r => new[]
                {
                    r.UserName, r.InvoiceCount.ToString("N0"), Money(r.Amount), $"{r.SharePercent:N1}"
                }).ToList();
                if (rows.Count == 0) rows.Add(["لا توجد بيانات", "", "", ""]);
                else rows.Add(["الإجمالي", model.UserRows.Sum(r => r.InvoiceCount).ToString("N0"), Money(model.UserRows.Sum(r => r.Amount)), ""]);
                break;
        }

        return MakeTable(titles, weights, rows, contentWidth, font, nameColumn);
    }

    private static Table MakeTable(string[] titles, double[] weights, IReadOnlyList<string[]> rows, double contentWidth, double font, int nameColumn)
    {
        var sum = weights.Sum();
        var padding = new Thickness(3, 2, 3, 2);
        var table = new Table
        {
            CellSpacing = 0, Margin = new Thickness(0, 0, 0, 8), BorderBrush = Navy,
            BorderThickness = new Thickness(LineWidth), FlowDirection = FlowDirection.RightToLeft
        };
        foreach (var w in weights)
            table.Columns.Add(new TableColumn { Width = new GridLength(contentWidth * w / sum) });

        var header = new TableRowGroup();
        var headerRow = new TableRow();
        for (var i = 0; i < titles.Length; i++)
            headerRow.Cells.Add(Cell(titles[i], padding, font, true, TextAlignment.Center, HeaderFill, NavyText, HeaderLine, i == titles.Length - 1));
        header.Rows.Add(headerRow); table.RowGroups.Add(header);

        var data = new TableRowGroup();
        for (var r = 0; r < rows.Count; r++)
        {
            var isTotal = r == rows.Count - 1 && (
                (rows[r].Length > 0 && rows[r][0] == "الإجمالي") ||
                (rows[r].Length > 1 && rows[r][1] == "الإجمالي"));
            var bg = isTotal ? TotalFill : (r % 2 == 1 ? AltRow : Brushes.White);
            var row = new TableRow();
            for (var c = 0; c < titles.Length; c++)
                row.Cells.Add(Cell(c < rows[r].Length ? rows[r][c] : "", padding, font, isTotal,
                    c == nameColumn ? TextAlignment.Right : TextAlignment.Center, bg, null, null, c == titles.Length - 1));
            data.Rows.Add(row);
        }
        table.RowGroups.Add(data);
        return table;
    }

    private static TableCell Cell(string text, Thickness padding, double fontSize, bool bold, TextAlignment align,
        Brush? background, Brush? foreground, Brush? border, bool isLast) =>
        new(new Paragraph(new Run(text ?? ""))
        {
            Margin = new Thickness(0), FontFamily = Font, FontSize = fontSize,
            FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
            Foreground = foreground ?? Ink, TextAlignment = align, FlowDirection = FlowDirection.RightToLeft
        })
        {
            Padding = padding, BorderBrush = border ?? Line,
            BorderThickness = isLast ? new Thickness(LineWidth, 0, 0, LineWidth) : new Thickness(0, 0, LineWidth, LineWidth),
            Background = background
        };

    private static TextBlock Caption(string text, double size, Brush foreground, FontWeight? weight = null) => new()
    {
        Text = text, FontFamily = Font, FontSize = size, FontWeight = weight ?? FontWeights.SemiBold,
        Foreground = foreground, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap,
        HorizontalAlignment = HorizontalAlignment.Center
    };

    private static BlockUIContainer Ui(UIElement child, Thickness margin) => new(child) { Margin = margin };
    private static string Money(decimal value) => value.ToString("N0");
    private static string Qty(decimal value) =>
        value == decimal.Truncate(value) ? value.ToString("N0") : value.ToString("N2");
    private static SolidColorBrush Brush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}

public enum DailyOperationsPrintDetailKind
{
    Users = 0,
    Payment = 1,
    Category = 2,
    Product = 3,
    Branch = 4
}

public sealed class DailyOperationsReportPrintModel
{
    public DateTime From { get; init; }
    public DateTime To { get; init; }
    public string DetailTitle { get; init; } = "مبيعات حسب المستخدم";
    public DailyOperationsPrintDetailKind DetailKind { get; init; }
    public string CashSalesText { get; init; } = "0";
    public string CashSalesCountText { get; init; } = "0";
    public string ExpensesText { get; init; } = "0";
    public string ExpenseCountText { get; init; } = "0";
    public string SalesReturnsText { get; init; } = "0";
    public string SalesReturnCountText { get; init; } = "0";
    public string SupplierPaymentsText { get; init; } = "0";
    public string SupplierPaymentCountText { get; init; } = "0";
    public string ReceiptsText { get; init; } = "0";
    public string ReceiptCountText { get; init; } = "0";
    public string OtherIncomeText { get; init; } = "0";
    public string OtherIncomeCountText { get; init; } = "0";
    public string NetAmountText { get; init; } = "0";
    public IReadOnlyList<DailyOperationsUserRow> UserRows { get; init; } = [];
    public IReadOnlyList<DailyOperationsPaymentMethodRow> PaymentRows { get; init; } = [];
    public IReadOnlyList<DailyOperationsCategoryRow> CategoryRows { get; init; } = [];
    public IReadOnlyList<DailyOperationsProductRow> ProductRows { get; init; } = [];
    public IReadOnlyList<DailyOperationsBranchRow> BranchRows { get; init; } = [];
}
