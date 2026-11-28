using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using AlMuhasib.Core.Interfaces.Services;

namespace AlMuhasib.Shared.Services;

/// <summary>
/// طباعة تقرير المبيعات بنفس بطاقات فاتورة المبيعات: شارة الفترة، بطاقتان،
/// جدول بترويسة كحلية فاتحة، وملخص مبالغ — مقروء بالطباعة العادية.
/// </summary>
public static class SalesReportDocumentBuilder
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
    private static readonly SolidColorBrush RemainBorder = Brush(0x8E, 0x24, 0x24);
    private static readonly SolidColorBrush RemainText = Brush(0x6D, 0x1B, 0x1B);

    private const double LineWidth = 1.15;

    public static FlowDocument Build(SalesReportPrintModel model)
    {
        var pageSize = InvoicePaperSizes.GetPageSize(InvoicePaperSizes.A4Landscape);
        var scale = pageSize.Width / InvoicePaperSizes.ReferenceWidth;
        var baseFont = 10.4 * scale;
        var pagePadding = new Thickness(24 * scale, 14 * scale, 24 * scale, 14 * scale);
        var contentWidth = Math.Max(240, pageSize.Width - pagePadding.Left - pagePadding.Right - 4);

        var doc = new FlowDocument
        {
            FontFamily = Font,
            FontSize = baseFont,
            Foreground = Ink,
            FlowDirection = FlowDirection.RightToLeft,
            PageWidth = pageSize.Width,
            PageHeight = pageSize.Height,
            PagePadding = pagePadding,
            ColumnWidth = contentWidth
        };

        PrintBrandingFlowDocumentHelper.PrependBrandingHeader(doc);
        doc.Blocks.Add(Ui(BuildMasthead(model, contentWidth, scale), new Thickness(0, 2, 0, 10)));
        doc.Blocks.Add(Ui(BuildInfoCards(model, contentWidth, scale, baseFont), new Thickness(0, 0, 0, 10)));
        doc.Blocks.Add(Ui(BuildTotalPills(model, contentWidth, scale, baseFont), new Thickness(0, 0, 0, 8)));

        doc.Blocks.Add(new Paragraph(new Run("تفاصيل الفواتير"))
        {
            FontFamily = Font,
            FontSize = baseFont + 2,
            FontWeight = FontWeights.Bold,
            Foreground = NavyText,
            Margin = new Thickness(0, 2 * scale, 0, 4 * scale)
        });
        doc.Blocks.Add(BuildInvoicesTable(model, contentWidth, baseFont));

        PrintBrandingFlowDocumentHelper.AppendBrandingFooter(
            doc,
            systemLine: $"طُبع بتاريخ: {DateTime.Now:yyyy/MM/dd HH:mm}");
        return doc;
    }

    private static UIElement BuildMasthead(SalesReportPrintModel model, double contentWidth, double scale)
    {
        var root = new StackPanel { Width = contentWidth, FlowDirection = FlowDirection.RightToLeft };
        var row = new Grid { FlowDirection = FlowDirection.RightToLeft };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(168 * scale) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(168 * scale) });

        var badge = new Border
        {
            Background = Brushes.White,
            BorderBrush = Navy,
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(14 * scale),
            Padding = new Thickness(8 * scale),
            MinHeight = 64 * scale,
            VerticalAlignment = VerticalAlignment.Center,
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
        Grid.SetColumn(badge, 0);
        row.Children.Add(badge);

        var center = new StackPanel
        {
            FlowDirection = FlowDirection.RightToLeft,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10 * scale, 0, 10 * scale, 0)
        };
        center.Children.Add(new TextBlock
        {
            Text = "تقرير المبيعات",
            FontFamily = Font,
            FontSize = 22 * scale,
            FontWeight = FontWeights.Bold,
            Foreground = NavyText,
            TextAlignment = TextAlignment.Center
        });
        center.Children.Add(new Border
        {
            Background = TotalFill,
            BorderBrush = Navy,
            BorderThickness = new Thickness(1.4),
            CornerRadius = new CornerRadius(16 * scale),
            Padding = new Thickness(14 * scale, 5 * scale, 14 * scale, 5 * scale),
            Margin = new Thickness(0, 8 * scale, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = new TextBlock
            {
                Text = $"{model.InvoiceCountText} فاتورة   ·   طُبع {DateTime.Now:yyyy/MM/dd HH:mm}",
                FontFamily = Font,
                FontSize = 12 * scale,
                FontWeight = FontWeights.SemiBold,
                Foreground = NavyText,
                TextAlignment = TextAlignment.Center
            }
        });
        Grid.SetColumn(center, 1);
        row.Children.Add(center);

        root.Children.Add(row);
        root.Children.Add(new Border
        {
            Height = 2.4 * scale,
            Background = Navy,
            Margin = new Thickness(0, 10 * scale, 0, 0)
        });
        return root;
    }

    private static UIElement BuildInfoCards(SalesReportPrintModel model, double contentWidth, double scale, double baseFont)
    {
        var filters = new List<(string Label, string Value)>
        {
            ("من", model.From.ToString("yyyy/MM/dd")),
            ("إلى", model.To.ToString("yyyy/MM/dd")),
            ("العميل", model.CustomerName),
            ("المخزن", model.WarehouseName),
            ("طريقة الدفع", model.PaymentMethodName)
        };

        var summary = new List<(string Label, string Value)>
        {
            ("إجمالي المبيعات", model.TotalSalesText),
            ("نقدي", model.CashSalesText),
            ("آجل", model.CreditSalesText),
            ("أقساط", model.InstallmentSalesText),
            ("عدد الفواتير", model.InvoiceCountText),
            ("متوسط الفاتورة", model.AverageInvoiceText),
            ("مبيعات اليوم", model.TodaySalesText),
            ("نسبة الشركة", model.TotalCompanyFeesText)
        };
        if (!string.IsNullOrWhiteSpace(model.TotalSalesUsdText))
            summary.Insert(1, ("مبيعات دولار", model.TotalSalesUsdText));

        var grid = new Grid { Width = contentWidth, FlowDirection = FlowDirection.RightToLeft };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10 * scale) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var left = InfoCard("نطاق التقرير", filters, baseFont, scale);
        var right = InfoCard("ملخص الأرقام", summary, baseFont, scale);
        Grid.SetColumn(left, 0);
        Grid.SetColumn(right, 2);
        grid.Children.Add(left);
        grid.Children.Add(right);
        return grid;
    }

    private static Border InfoCard(string title, IReadOnlyList<(string Label, string Value)> rows, double baseFont, double scale)
    {
        var stack = new StackPanel { FlowDirection = FlowDirection.LeftToRight };
        stack.Children.Add(new TextBlock
        {
            Text = title,
            FontFamily = Font,
            FontSize = baseFont + 1.2,
            FontWeight = FontWeights.Bold,
            Foreground = NavyText,
            TextAlignment = TextAlignment.Center,
            FlowDirection = FlowDirection.RightToLeft,
            Margin = new Thickness(0, 0, 0, 6)
        });
        stack.Children.Add(new Border
        {
            Height = 1.4 * scale,
            Background = Navy,
            Margin = new Thickness(20 * scale, 0, 20 * scale, 6)
        });
        foreach (var (label, value) in rows)
        {
            var line = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                FlowDirection = FlowDirection.LeftToRight,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 1.5, 0, 1.5)
            };
            line.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(value) ? "—" : value,
                FontFamily = Font,
                FontSize = baseFont,
                FontWeight = FontWeights.SemiBold,
                Foreground = Ink,
                FlowDirection = FlowDirection.RightToLeft,
                TextAlignment = TextAlignment.Right,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 250 * scale
            });
            line.Children.Add(new TextBlock
            {
                Text = $"{label}:",
                FontFamily = Font,
                FontSize = baseFont,
                FontWeight = FontWeights.SemiBold,
                Foreground = NavyText,
                FlowDirection = FlowDirection.RightToLeft,
                Margin = new Thickness(8, 0, 0, 0)
            });
            stack.Children.Add(line);
        }

        return new Border
        {
            CornerRadius = new CornerRadius(12 * scale),
            BorderBrush = Navy,
            BorderThickness = new Thickness(1.4),
            Background = CardFill,
            Padding = new Thickness(12 * scale, 8 * scale, 12 * scale, 8 * scale),
            Child = stack
        };
    }

    private static UIElement BuildTotalPills(SalesReportPrintModel model, double contentWidth, double scale, double baseFont)
    {
        var grid = new Grid { Width = contentWidth, FlowDirection = FlowDirection.RightToLeft };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10 * scale) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var net = AmountPill("الصافي", model.NetTotalText, scale, baseFont, filled: true, remain: false);
        var remain = AmountPill("المتبقي", model.RemainingTotalText, scale, baseFont, filled: false, remain: true);
        Grid.SetColumn(net, 0);
        Grid.SetColumn(remain, 2);
        grid.Children.Add(net);
        grid.Children.Add(remain);
        return grid;
    }

    private static Border AmountPill(string label, string value, double scale, double baseFont, bool filled, bool remain)
    {
        var text = new TextBlock
        {
            FontFamily = Font,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            FlowDirection = FlowDirection.RightToLeft,
            Foreground = remain ? RemainText : NavyText
        };
        text.Inlines.Add(new Run(label + ": ") { FontWeight = FontWeights.SemiBold, FontSize = baseFont });
        text.Inlines.Add(new Run(value) { FontWeight = FontWeights.Bold, FontSize = baseFont + 1.5 });
        return new Border
        {
            CornerRadius = new CornerRadius(12 * scale),
            Background = filled ? TotalFill : Brushes.White,
            BorderBrush = remain ? RemainBorder : Navy,
            BorderThickness = new Thickness(filled ? 1.3 : 1.6),
            Padding = new Thickness(12 * scale, 8 * scale, 12 * scale, 8 * scale),
            Child = text
        };
    }

    private static Table BuildInvoicesTable(SalesReportPrintModel model, double contentWidth, double font)
    {
        string[] titles;
        double[] weights;
        if (model.ShowMobileShopColumns)
        {
            titles =
            [
                "ت", "رقم الفاتورة", "النوع", "التاريخ", "العميل", "المخزن", "الدفع",
                "المبلغ", "الخصم", "الصافي", "نسبة الشركة", "المدفوع", "المتبقي",
                "انتهاء الضمان", "حالة الضمان", "المتبقي للضمان"
            ];
            weights = [28, 78, 52, 68, 110, 70, 52, 70, 55, 70, 65, 65, 65, 72, 60, 70];
        }
        else
        {
            titles =
            [
                "ت", "رقم الفاتورة", "النوع", "التاريخ", "العميل", "المخزن", "الدفع",
                "المبلغ", "الخصم", "الصافي", "نسبة الشركة", "المدفوع", "المتبقي"
            ];
            weights = [30, 90, 58, 75, 140, 85, 60, 80, 60, 80, 72, 72, 72];
        }

        var rows = new List<string[]>();
        var index = 1;
        foreach (var r in model.Rows)
        {
            if (model.ShowMobileShopColumns)
            {
                rows.Add(
                [
                    index.ToString(),
                    r.InvoiceNumber,
                    r.InvoiceTypeLabel,
                    r.Date.ToString("yyyy/MM/dd"),
                    r.CustomerName,
                    r.WarehouseName,
                    r.PaymentMethod,
                    Money(r.TotalAmount),
                    Money(r.Discount),
                    Money(r.NetAmount),
                    Money(r.CompanyFeeAmount),
                    Money(r.PaidAmount),
                    Money(r.RemainingAmount),
                    r.WarrantyEndDate?.ToString("yyyy/MM/dd") ?? "—",
                    string.IsNullOrWhiteSpace(r.WarrantyStatusLabel) ? "—" : r.WarrantyStatusLabel,
                    string.IsNullOrWhiteSpace(r.WarrantyRemainingLabel) ? "—" : r.WarrantyRemainingLabel
                ]);
            }
            else
            {
                rows.Add(
                [
                    index.ToString(),
                    r.InvoiceNumber,
                    r.InvoiceTypeLabel,
                    r.Date.ToString("yyyy/MM/dd"),
                    r.CustomerName,
                    r.WarehouseName,
                    r.PaymentMethod,
                    Money(r.TotalAmount),
                    Money(r.Discount),
                    Money(r.NetAmount),
                    Money(r.CompanyFeeAmount),
                    Money(r.PaidAmount),
                    Money(r.RemainingAmount)
                ]);
            }
            index++;
        }

        if (rows.Count == 0)
            rows.Add(EmptyRow(titles.Length, "لا توجد فواتير في هذه الفترة"));
        else
        {
            var total = model.ShowMobileShopColumns
                ? new[]
                {
                    "", "الإجمالي", "", "", "", "", "",
                    Money(model.Rows.Sum(r => r.TotalAmount)),
                    Money(model.Rows.Sum(r => r.Discount)),
                    Money(model.Rows.Sum(r => r.NetAmount)),
                    Money(model.Rows.Sum(r => r.CompanyFeeAmount)),
                    Money(model.Rows.Sum(r => r.PaidAmount)),
                    Money(model.Rows.Sum(r => r.RemainingAmount)),
                    "", "", ""
                }
                : new[]
                {
                    "", "الإجمالي", "", "", "", "", "",
                    Money(model.Rows.Sum(r => r.TotalAmount)),
                    Money(model.Rows.Sum(r => r.Discount)),
                    Money(model.Rows.Sum(r => r.NetAmount)),
                    Money(model.Rows.Sum(r => r.CompanyFeeAmount)),
                    Money(model.Rows.Sum(r => r.PaidAmount)),
                    Money(model.Rows.Sum(r => r.RemainingAmount))
                };
            rows.Add(total);
        }

        return BuildTable(titles, weights, rows, contentWidth, font, nameColumn: 4, boldLastRow: rows.Count > 0);
    }

    private static string[] EmptyRow(int columns, string message)
    {
        var row = new string[columns];
        row[0] = message;
        for (var i = 1; i < columns; i++)
            row[i] = "";
        return row;
    }

    private static Table BuildTable(
        string[] titles,
        double[] weights,
        IReadOnlyList<string[]> rows,
        double contentWidth,
        double font,
        int nameColumn,
        bool boldLastRow)
    {
        var sum = weights.Sum();
        var padding = new Thickness(3, 2, 3, 2);
        var table = new Table
        {
            CellSpacing = 0,
            Margin = new Thickness(0, 0, 0, 8),
            BorderBrush = Navy,
            BorderThickness = new Thickness(LineWidth),
            FlowDirection = FlowDirection.RightToLeft
        };
        foreach (var weight in weights)
            table.Columns.Add(new TableColumn { Width = new GridLength(contentWidth * weight / sum) });

        var header = new TableRowGroup();
        var headerRow = new TableRow();
        for (var i = 0; i < titles.Length; i++)
        {
            headerRow.Cells.Add(Cell(
                titles[i],
                padding,
                font,
                bold: true,
                background: HeaderFill,
                foreground: NavyText,
                border: HeaderLine,
                isLast: i == titles.Length - 1));
        }
        header.Rows.Add(headerRow);
        table.RowGroups.Add(header);

        var data = new TableRowGroup();
        for (var r = 0; r < rows.Count; r++)
        {
            var isTotal = boldLastRow && r == rows.Count - 1 && rows[r].Length > 1 && rows[r][1] == "الإجمالي";
            var background = isTotal ? TotalFill : (r % 2 == 1 ? AltRow : Brushes.White);
            var row = new TableRow();
            var values = rows[r];
            for (var c = 0; c < titles.Length; c++)
            {
                var text = c < values.Length ? values[c] : "";
                row.Cells.Add(Cell(
                    text,
                    padding,
                    font,
                    bold: isTotal,
                    background: background,
                    isLast: c == titles.Length - 1,
                    align: c == nameColumn || c == 1 ? TextAlignment.Right : TextAlignment.Center));
            }
            data.Rows.Add(row);
        }
        table.RowGroups.Add(data);
        return table;
    }

    private static TableCell Cell(
        string text,
        Thickness padding,
        double fontSize,
        bool bold = false,
        TextAlignment align = TextAlignment.Center,
        Brush? background = null,
        Brush? foreground = null,
        Brush? border = null,
        bool isLast = false) =>
        new(new Paragraph(new Run(text ?? string.Empty))
        {
            Margin = new Thickness(0),
            FontFamily = Font,
            FontSize = fontSize,
            FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
            Foreground = foreground ?? Ink,
            TextAlignment = align,
            FlowDirection = FlowDirection.RightToLeft
        })
        {
            Padding = padding,
            BorderBrush = border ?? Line,
            BorderThickness = isLast
                ? new Thickness(LineWidth, 0, 0, LineWidth)
                : new Thickness(0, 0, LineWidth, LineWidth),
            Background = background
        };

    private static TextBlock Caption(string text, double size, Brush foreground, FontWeight? weight = null) => new()
    {
        Text = text,
        FontFamily = Font,
        FontSize = size,
        FontWeight = weight ?? FontWeights.SemiBold,
        Foreground = foreground,
        TextAlignment = TextAlignment.Center,
        TextWrapping = TextWrapping.Wrap,
        HorizontalAlignment = HorizontalAlignment.Center
    };

    private static BlockUIContainer Ui(UIElement child, Thickness margin) => new(child) { Margin = margin };

    private static string Money(decimal value) => value.ToString("N0");

    private static SolidColorBrush Brush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}

public sealed class SalesReportPrintModel
{
    public DateTime From { get; init; }
    public DateTime To { get; init; }
    public string CustomerName { get; init; } = "الكل";
    public string WarehouseName { get; init; } = "كل المخازن";
    public string PaymentMethodName { get; init; } = "الكل";
    public bool ShowMobileShopColumns { get; init; }
    public string TotalSalesText { get; init; } = "0";
    public string? TotalSalesUsdText { get; init; }
    public string CashSalesText { get; init; } = "0";
    public string CreditSalesText { get; init; } = "0";
    public string InstallmentSalesText { get; init; } = "0";
    public string InvoiceCountText { get; init; } = "0";
    public string AverageInvoiceText { get; init; } = "0";
    public string TodaySalesText { get; init; } = "0";
    public string TotalCompanyFeesText { get; init; } = "0";
    public string NetTotalText { get; init; } = "0";
    public string RemainingTotalText { get; init; } = "0";
    public IReadOnlyList<SalesReportRow> Rows { get; init; } = [];
}
