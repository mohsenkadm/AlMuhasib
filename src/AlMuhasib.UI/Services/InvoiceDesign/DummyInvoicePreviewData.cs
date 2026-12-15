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
        ["Notes"] = "شكراً لتعاملكم معنا — بيانات تجريبية للمعاينة فقط.",
        ["CustomerName"] = "مؤسسة النور",
        ["CustomerPhone"] = "0770 000 0000",
        ["CustomerAddress"] = "بغداد - الكرادة",
        ["Subtotal"] = "المجموع الفرعي: 250,000",
        ["DiscountTotal"] = "إجمالي الخصم: 10,000",
        ["Tax"] = "الضريبة: 12,000",
        ["GrandTotal"] = "المبلغ النهائي: 252,000",
        ["PaidAmount"] = "المبلغ المدفوع: 200,000",
        ["RemainingAmount"] = "المبلغ المتبقي: 52,000",
    };

    public static readonly IReadOnlyList<DummyLineItem> Lines =
    [
        new("منتج أ", "قطعة", "2", "50,000", "0", "100,000"),
        new("منتج ب", "علبة", "5", "20,000", "5,000", "95,000"),
        new("منتج ج", "قطعة", "1", "55,000", "0", "55,000"),
        new("خدمة توصيل", "خدمة", "1", "10,000", "5,000", "5,000"),
        new("منتج د", "كرتون", "3", "15,000", "0", "45,000"),
    ];

    public static string Resolve(string? fieldKey, string fallback)
    {
        if (string.IsNullOrWhiteSpace(fieldKey))
            return fallback;
        return Fields.TryGetValue(fieldKey, out var value) ? value : fallback;
    }

    public sealed record DummyLineItem(
        string Description,
        string Unit,
        string Quantity,
        string Price,
        string Discount,
        string LineTotal);
}
