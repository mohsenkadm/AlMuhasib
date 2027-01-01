namespace AlMuhasib.UI.Services.InvoiceDesign;

/// <summary>
/// Fake invoice values used only for designer preview / PDF / test print.
/// Never reads from the accounting database.
/// </summary>
public static class DummyInvoicePreviewData
{
    public static readonly IReadOnlyDictionary<string, string> Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["CompanyName"] = "شركة قيد للتجارة",
        ["InvoiceNumber"] = "INV-2026-0042",
        ["Number"] = "1",
        ["InvoiceDate"] = DateTime.Today.ToString("yyyy/MM/dd"),
        ["InvoiceType"] = "فاتورة مبيعات",
        ["EmployeeName"] = "أحمد المحاسبي",
        ["Currency"] = "د.ع",
        ["Notes"] = "ملاحظة: شكراً لتعاملكم معنا — بيانات تجريبية للمعاينة فقط.",
        ["CustomerName"] = "مؤسسة النور",
        ["CustomerPhone"] = "0770 000 0000",
        ["CustomerAddress"] = "بغداد - الكرادة",
        ["PaymentMethod"] = "نقدي",
        ["WarehouseName"] = "المخزن الرئيسي",
        ["Subtotal"] = "250,000 د.ع",
        ["DiscountTotal"] = "10,000 د.ع",
        ["Tax"] = "12,000 د.ع",
        ["GrandTotal"] = "252,000 د.ع",
        ["PaidAmount"] = "200,000 د.ع",
        ["RemainingAmount"] = "52,000 د.ع",
        ["SalesBarcode"] = "INV-2026-0042",
    };

    public static readonly IReadOnlyList<DummyLineItem> Lines =
    [
        new("منتج أ", "قطعة", "2", "50,000", "0", "100,000", "المخزن الرئيسي"),
        new("منتج ب", "علبة", "5", "20,000", "5", "95,000", "المخزن الرئيسي"),
        new("منتج ج", "قطعة", "1", "55,000", "0", "55,000", "مخزن الفرع"),
        new("خدمة توصيل", "خدمة", "1", "10,000", "5", "5,000", "المخزن الرئيسي"),
        new("منتج د", "كرتون", "3", "15,000", "0", "45,000", "مخزن الفرع"),
    ];

    public static string Resolve(string? fieldKey, string fallback)
    {
        if (string.IsNullOrWhiteSpace(fieldKey))
            return fallback;
        if (!Fields.TryGetValue(fieldKey, out var value))
            return fallback;
        return KeepLabel(fallback, value);
    }

    public static string KeepLabel(string fallback, string value)
    {
        if (string.IsNullOrWhiteSpace(fallback))
            return value;

        var idx = fallback.IndexOf(':');
        if (idx > 0 && idx <= 28)
            return fallback[..(idx + 1)] + " " + value;

        return value;
    }

    public sealed record DummyLineItem(
        string Description,
        string Unit,
        string Quantity,
        string Price,
        string Discount,
        string LineTotal,
        string Warehouse = "المخزن الرئيسي");
}
