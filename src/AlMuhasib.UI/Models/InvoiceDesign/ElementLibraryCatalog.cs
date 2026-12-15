using MaterialDesignThemes.Wpf;

namespace AlMuhasib.UI.Models.InvoiceDesign;

public sealed class ElementLibraryCategory
{
    public string Title { get; init; } = string.Empty;
    public PackIconKind Icon { get; init; }
    public List<ElementLibraryItem> Items { get; init; } = [];
}

public sealed class ElementLibraryItem
{
    public string Title { get; init; } = string.Empty;
    public PackIconKind Icon { get; init; }
    public DesignElementType ElementType { get; init; }
    public string? FieldKey { get; init; }
    public string? DefaultText { get; init; }
    public string DragPayload => $"{ElementType}|{FieldKey}|{DefaultText}";
}

public static class ElementLibraryCatalog
{
    public static IReadOnlyList<ElementLibraryCategory> Create() =>
    [
        new ElementLibraryCategory
        {
            Title = "عناصر النصوص",
            Icon = PackIconKind.FormatText,
            Items =
            [
                Item("نص عادي", PackIconKind.FormatText, DesignElementType.Text, null, "نص تجريبي"),
                Item("عنوان رئيسي", PackIconKind.FormatHeaderPound, DesignElementType.Heading, null, "عنوان رئيسي"),
                Item("عنوان فرعي", PackIconKind.FormatHeaderPound, DesignElementType.Subheading, null, "عنوان فرعي"),
                Item("نص متعدد الأسطر", PackIconKind.TextBox, DesignElementType.MultilineText, null, "نص متعدد الأسطر\nسطر ثانٍ"),
            ]
        },
        new ElementLibraryCategory
        {
            Title = "بيانات الفاتورة",
            Icon = PackIconKind.FileDocumentOutline,
            Items =
            [
                Item("اسم الشركة", PackIconKind.Domain, DesignElementType.PlaceholderField, "CompanyName", "{{اسم الشركة}}"),
                Item("شعار الشركة", PackIconKind.ImageOutline, DesignElementType.Image, "CompanyLogo", null),
                Item("رقم الفاتورة", PackIconKind.Numeric, DesignElementType.PlaceholderField, "InvoiceNumber", "{{رقم الفاتورة}}"),
                Item("تاريخ الفاتورة", PackIconKind.Calendar, DesignElementType.PlaceholderField, "InvoiceDate", "{{تاريخ الفاتورة}}"),
                Item("نوع الفاتورة", PackIconKind.TagOutline, DesignElementType.PlaceholderField, "InvoiceType", "{{نوع الفاتورة}}"),
                Item("اسم الموظف", PackIconKind.AccountTie, DesignElementType.PlaceholderField, "EmployeeName", "{{اسم الموظف}}"),
                Item("العملة", PackIconKind.CurrencyUsd, DesignElementType.PlaceholderField, "Currency", "{{العملة}}"),
                Item("ملاحظات الفاتورة", PackIconKind.NoteText, DesignElementType.PlaceholderField, "Notes", "{{ملاحظات الفاتورة}}"),
            ]
        },
        new ElementLibraryCategory
        {
            Title = "بيانات العميل",
            Icon = PackIconKind.AccountOutline,
            Items =
            [
                Item("اسم العميل", PackIconKind.Account, DesignElementType.PlaceholderField, "CustomerName", "{{اسم العميل}}"),
                Item("هاتف العميل", PackIconKind.Phone, DesignElementType.PlaceholderField, "CustomerPhone", "{{هاتف العميل}}"),
                Item("عنوان العميل", PackIconKind.MapMarker, DesignElementType.PlaceholderField, "CustomerAddress", "{{عنوان العميل}}"),
            ]
        },
        new ElementLibraryCategory
        {
            Title = "جدول الأصناف",
            Icon = PackIconKind.Table,
            Items =
            [
                Item("جدول البنود", PackIconKind.TableLarge, DesignElementType.ItemsTable, "ItemsTable", null),
            ]
        },
        new ElementLibraryCategory
        {
            Title = "الإجماليات",
            Icon = PackIconKind.CashMultiple,
            Items =
            [
                Item("المجموع الفرعي", PackIconKind.Sigma, DesignElementType.TotalsField, "Subtotal", "{{المجموع الفرعي}}"),
                Item("إجمالي الخصم", PackIconKind.Percent, DesignElementType.TotalsField, "DiscountTotal", "{{إجمالي الخصم}}"),
                Item("الضريبة", PackIconKind.ReceiptText, DesignElementType.TotalsField, "Tax", "{{الضريبة}}"),
                Item("المبلغ النهائي", PackIconKind.CashCheck, DesignElementType.TotalsField, "GrandTotal", "{{المبلغ النهائي}}"),
                Item("المبلغ المدفوع", PackIconKind.CashPlus, DesignElementType.TotalsField, "PaidAmount", "{{المبلغ المدفوع}}"),
                Item("المبلغ المتبقي", PackIconKind.CashMinus, DesignElementType.TotalsField, "RemainingAmount", "{{المبلغ المتبقي}}"),
            ]
        },
        new ElementLibraryCategory
        {
            Title = "عناصر بصرية",
            Icon = PackIconKind.ShapeOutline,
            Items =
            [
                Item("صورة / شعار", PackIconKind.Image, DesignElementType.Image, null, null),
                Item("خط أفقي", PackIconKind.Minus, DesignElementType.Line, null, null),
                Item("خط عمودي", PackIconKind.Pipe, DesignElementType.Line, "Vertical", null),
                Item("مستطيل", PackIconKind.RectangleOutline, DesignElementType.Rectangle, null, null),
                Item("مربع", PackIconKind.SquareOutline, DesignElementType.Rectangle, "Square", null),
                Item("دائرة", PackIconKind.CircleOutline, DesignElementType.Ellipse, null, null),
                Item("إطار", PackIconKind.BorderAllVariant, DesignElementType.Frame, null, null),
                Item("فاصل", PackIconKind.MinusThick, DesignElementType.Separator, null, null),
                Item("QR Code", PackIconKind.Qrcode, DesignElementType.QrCode, null, "QAID-DEMO"),
                Item("باركود", PackIconKind.Barcode, DesignElementType.Barcode, null, "123456789012"),
            ]
        }
    ];

    private static ElementLibraryItem Item(
        string title,
        PackIconKind icon,
        DesignElementType type,
        string? fieldKey,
        string? defaultText) => new()
    {
        Title = title,
        Icon = icon,
        ElementType = type,
        FieldKey = fieldKey,
        DefaultText = defaultText
    };
}
