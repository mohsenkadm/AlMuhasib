using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace AlMuhasib.Shared.Services;

/// <summary>
/// قالب طباعة مشترك بهوية بطاقات فاتورة المبيعات — بدون توقيع/اعتماد.
/// </summary>
public static class CardStyleReportDocumentBuilder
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

    public static FlowDocument Build(CardStyleReportPrintModel model)
    {
        var landscape = model.Landscape;
        var pageSize = InvoicePaperSizes.GetPageSize(landscape ? InvoicePaperSizes.A4Landscape : InvoicePaperSizes.A4);
        var scale = pageSize.Width / InvoicePaperSizes.ReferenceWidth;
        var baseFont = (landscape ? 10.2 : 11.0) * scale;
        var pagePadding = new Thickness(22 * scale, 14 * scale, 22 * scale, 14 * scale);
        var contentWidth = Math.Max(240, pageSize.Width - pagePadding.Left - pagePadding.Right - 4);

        var doc = new FlowDocument
        {
            FontFamily = Font, FontSize = baseFont, Foreground = Ink, FlowDirection = FlowDirection.RightToLeft,
            PageWidth = pageSize.Width, PageHeight = pageSize.Height, PagePadding = pagePadding, ColumnWidth = contentWidth
        };

        PrintBrandingFlowDocumentHelper.PrependBrandingHeader(doc);
        doc.Blocks.Add(Ui(BuildMasthead(model, contentWidth, scale), new Thickness(0, 2, 0, 10)));

        if (model.FilterRows.Count > 0 || model.SummaryRows.Count > 0)
            doc.Blocks.Add(Ui(BuildCards(model, contentWidth, scale, baseFont), new Thickness(0, 0, 0, 10)));

        if (!string.IsNullOrWhiteSpace(model.LeftPillLabel) || !string.IsNullOrWhiteSpace(model.RightPillLabel))
            doc.Blocks.Add(Ui(BuildPills(model, contentWidth, scale, baseFont), new Thickness(0, 0, 0, 8)));

        if (!string.IsNullOrWhiteSpace(model.TableTitle))
        {
            doc.Blocks.Add(new Paragraph(new Run(model.TableTitle))
            {
                FontFamily = Font, FontSize = baseFont + 2, FontWeight = FontWeights.Bold, Foreground = NavyText,
                Margin = new Thickness(0, 2 * scale, 0, 4 * scale)
            });
        }

        doc.Blocks.Add(BuildTable(model, contentWidth, baseFont));
        PrintBrandingFlowDocumentHelper.AppendBrandingFooter(doc, systemLine: $"طُبع بتاريخ: {DateTime.Now:yyyy/MM/dd HH:mm}");
        return doc;
    }

    /// <summary>بناء المستند وفتح معاينة الطباعة مباشرة — بدون توقيع/اعتماد.</summary>
    public static void PrintWithPreview(CardStyleReportPrintModel model)
    {
        var document = Build(model);
        DocumentPrintHelper.PrintWithPreview(
            document,
            model.Title,
            InvoicePaperSizes.GetPageSize(
                model.Landscape ? InvoicePaperSizes.A4Landscape : InvoicePaperSizes.A4));
    }

    private static UIElement BuildMasthead(CardStyleReportPrintModel model, double contentWidth, double scale)
    {
        var root = new StackPanel { Width = contentWidth, FlowDirection = FlowDirection.RightToLeft };
        var row = new Grid { FlowDirection = FlowDirection.RightToLeft };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150 * scale) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150 * scale) });

        if (model.From.HasValue || model.To.HasValue)
        {
            var badge = new Border
            {
                Background = Brushes.White, BorderBrush = Navy, BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(14 * scale), Padding = new Thickness(8 * scale),
                MinHeight = 58 * scale, VerticalAlignment = VerticalAlignment.Center,
                Child = new StackPanel
                {
                    FlowDirection = FlowDirection.RightToLeft,
                    Children =
                    {
                        Cap("الفترة", 10 * scale),
                        Cap((model.From ?? DateTime.Today).ToString("yyyy/MM/dd"), 12 * scale, true),
                        Cap((model.To ?? DateTime.Today).ToString("yyyy/MM/dd"), 12 * scale, true)
                    }
                }
            };
            Grid.SetColumn(badge, 0);
            row.Children.Add(badge);
        }

        var center = new StackPanel
        {
            FlowDirection = FlowDirection.RightToLeft, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8 * scale, 0, 8 * scale, 0)
        };
        center.Children.Add(new TextBlock
        {
            Text = model.Title, FontFamily = Font, FontSize = 20 * scale, FontWeight = FontWeights.Bold,
            Foreground = NavyText, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap
        });
        var pill = string.IsNullOrWhiteSpace(model.PillText)
            ? $"طُبع {DateTime.Now:yyyy/MM/dd HH:mm}"
            : $"{model.PillText}   ·   طُبع {DateTime.Now:yyyy/MM/dd HH:mm}";
        center.Children.Add(new Border
        {
            Background = TotalFill, BorderBrush = Navy, BorderThickness = new Thickness(1.4),
            CornerRadius = new CornerRadius(16 * scale),
            Padding = new Thickness(12 * scale, 5 * scale, 12 * scale, 5 * scale),
            Margin = new Thickness(0, 8 * scale, 0, 0), HorizontalAlignment = HorizontalAlignment.Center,
            Child = new TextBlock
            {
                Text = pill, FontFamily = Font, FontSize = 11.5 * scale, FontWeight = FontWeights.SemiBold,
                Foreground = NavyText, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap
            }
        });
        Grid.SetColumn(center, 1);
        row.Children.Add(center);
        root.Children.Add(row);
        root.Children.Add(new Border { Height = 2.4 * scale, Background = Navy, Margin = new Thickness(0, 10 * scale, 0, 0) });
        return root;
    }

    private static UIElement BuildCards(CardStyleReportPrintModel model, double contentWidth, double scale, double baseFont)
    {
        var filters = model.FilterRows.Count > 0 ? model.FilterRows : [("—", "—")];
        var summary = model.SummaryRows.Count > 0 ? model.SummaryRows : [("—", "—")];
        var grid = new Grid { Width = contentWidth, FlowDirection = FlowDirection.RightToLeft };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10 * scale) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var left = Card(string.IsNullOrWhiteSpace(model.FilterCardTitle) ? "نطاق التقرير" : model.FilterCardTitle, filters, baseFont, scale);
        var right = Card(string.IsNullOrWhiteSpace(model.SummaryCardTitle) ? "ملخص الأرقام" : model.SummaryCardTitle, summary, baseFont, scale);
        Grid.SetColumn(left, 0); Grid.SetColumn(right, 2);
        grid.Children.Add(left); grid.Children.Add(right);
        return grid;
    }

    private static Border Card(string title, IReadOnlyList<(string Label, string Value)> rows, double baseFont, double scale)
    {
        var stack = new StackPanel { FlowDirection = FlowDirection.LeftToRight };
        stack.Children.Add(new TextBlock
        {
            Text = title, FontFamily = Font, FontSize = baseFont + 1.1, FontWeight = FontWeights.Bold,
            Foreground = NavyText, TextAlignment = TextAlignment.Center, FlowDirection = FlowDirection.RightToLeft,
            Margin = new Thickness(0, 0, 0, 6)
        });
        stack.Children.Add(new Border { Height = 1.4 * scale, Background = Navy, Margin = new Thickness(18 * scale, 0, 18 * scale, 6) });
        foreach (var (label, value) in rows)
        {
            var line = new StackPanel
            {
                Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.LeftToRight,
                HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 1.4, 0, 1.4)
            };
            line.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(value) ? "—" : value, FontFamily = Font, FontSize = baseFont,
                FontWeight = FontWeights.SemiBold, Foreground = Ink, FlowDirection = FlowDirection.RightToLeft,
                TextAlignment = TextAlignment.Right, TextWrapping = TextWrapping.Wrap, MaxWidth = 250 * scale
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
            Background = CardFill, Padding = new Thickness(11 * scale, 8 * scale, 11 * scale, 8 * scale), Child = stack
        };
    }

    private static UIElement BuildPills(CardStyleReportPrintModel model, double contentWidth, double scale, double baseFont)
    {
        var grid = new Grid { Width = contentWidth, FlowDirection = FlowDirection.RightToLeft };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10 * scale) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var left = Pill(model.LeftPillLabel ?? "", model.LeftPillValue ?? "—", scale, baseFont, false);
        var right = Pill(model.RightPillLabel ?? "", model.RightPillValue ?? "—", scale, baseFont, true);
        Grid.SetColumn(left, 0); Grid.SetColumn(right, 2);
        grid.Children.Add(left); grid.Children.Add(right);
        return grid;
    }

    private static Border Pill(string label, string value, double scale, double baseFont, bool filled)
    {
        var text = new TextBlock
        {
            FontFamily = Font, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap,
            FlowDirection = FlowDirection.RightToLeft, Foreground = NavyText
        };
        if (!string.IsNullOrWhiteSpace(label))
            text.Inlines.Add(new Run(label + ": ") { FontWeight = FontWeights.SemiBold, FontSize = baseFont });
        text.Inlines.Add(new Run(value) { FontWeight = FontWeights.Bold, FontSize = baseFont + 1.4 });
        return new Border
        {
            CornerRadius = new CornerRadius(12 * scale), Background = filled ? TotalFill : Brushes.White,
            BorderBrush = Navy, BorderThickness = new Thickness(filled ? 1.3 : 1.6),
            Padding = new Thickness(11 * scale, 7 * scale, 11 * scale, 7 * scale), Child = text
        };
    }

    private static Table BuildTable(CardStyleReportPrintModel model, double contentWidth, double font)
    {
        var titles = model.Columns;
        var weights = model.ColumnWeights is { Length: > 0 } w && w.Length == titles.Length
            ? w
            : Enumerable.Repeat(1d, titles.Length).ToArray();
        var rows = model.Rows.ToList();
        if (rows.Count == 0)
        {
            var empty = new string[titles.Length];
            empty[0] = "لا توجد بيانات";
            for (var i = 1; i < titles.Length; i++) empty[i] = "";
            rows.Add(empty);
        }

        var sum = weights.Sum();
        var padding = new Thickness(3, 2, 3, 2);
        var table = new Table
        {
            CellSpacing = 0, Margin = new Thickness(0, 0, 0, 8), BorderBrush = Navy,
            BorderThickness = new Thickness(LineWidth), FlowDirection = FlowDirection.RightToLeft
        };
        foreach (var weight in weights)
            table.Columns.Add(new TableColumn { Width = new GridLength(contentWidth * weight / sum) });

        var header = new TableRowGroup();
        var headerRow = new TableRow();
        for (var i = 0; i < titles.Length; i++)
            headerRow.Cells.Add(Cell(titles[i], padding, font, true, TextAlignment.Center, HeaderFill, NavyText, HeaderLine, i == titles.Length - 1));
        header.Rows.Add(headerRow);
        table.RowGroups.Add(header);

        var data = new TableRowGroup();
        for (var r = 0; r < rows.Count; r++)
        {
            var isTotal = model.BoldLastRow && r == rows.Count - 1;
            var bg = isTotal ? TotalFill : (r % 2 == 1 ? AltRow : Brushes.White);
            var row = new TableRow();
            for (var c = 0; c < titles.Length; c++)
            {
                var text = c < rows[r].Length ? rows[r][c] : "";
                var align = c == model.NameColumnIndex ? TextAlignment.Right : TextAlignment.Center;
                row.Cells.Add(Cell(text, padding, font, isTotal, align, bg, null, null, c == titles.Length - 1));
            }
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

    private static TextBlock Cap(string text, double size, bool bold = false) => new()
    {
        Text = text, FontFamily = Font, FontSize = size,
        FontWeight = bold ? FontWeights.Bold : FontWeights.SemiBold, Foreground = NavyText,
        TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center
    };

    private static BlockUIContainer Ui(UIElement child, Thickness margin) => new(child) { Margin = margin };

    private static SolidColorBrush Brush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}

public sealed class CardStyleReportPrintModel
{
    public string Title { get; init; } = string.Empty;
    public DateTime? From { get; init; }
    public DateTime? To { get; init; }
    public string? PillText { get; init; }
    public string FilterCardTitle { get; init; } = "نطاق التقرير";
    public string SummaryCardTitle { get; init; } = "ملخص الأرقام";
    public IReadOnlyList<(string Label, string Value)> FilterRows { get; init; } = [];
    public IReadOnlyList<(string Label, string Value)> SummaryRows { get; init; } = [];
    public string? LeftPillLabel { get; init; }
    public string? LeftPillValue { get; init; }
    public string? RightPillLabel { get; init; }
    public string? RightPillValue { get; init; }
    public string TableTitle { get; init; } = "التفاصيل";
    public string[] Columns { get; init; } = [];
    public double[]? ColumnWeights { get; init; }
    public IReadOnlyList<string[]> Rows { get; init; } = [];
    public int NameColumnIndex { get; init; }
    public bool BoldLastRow { get; init; }
    public bool Landscape { get; init; } = true;
}
