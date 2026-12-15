namespace AlMuhasib.Core;

/// <summary>
/// باركود فاتورة المبيعات = رقم الفاتورة بعد التنظيف.
/// القيمة مشتقة من الرقم المحفوظ، لذلك تبقى نفسها عند كل إعادة طباعة.
/// </summary>
public static class SalesInvoiceBarcode
{
    public const int MaxLength = 50;

    /// <summary>القيمة المطبوعة داخل الباركود، أو null إن لم تكن صالحة لـ Code 128.</summary>
    public static string? Encode(string? invoiceNumber)
    {
        var normalized = Normalize(invoiceNumber);
        if (!CanEncode(normalized))
            return null;

        return normalized;
    }

    /// <summary>تنظيف قراءة الماسح أو الإدخال اليدوي قبل البحث.</summary>
    public static string Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        var text = raw.Trim().Trim('\uFEFF', '*', '\u0002', '\u0003', '\u001d');
        return text.ToUpperInvariant();
    }

    public static bool CanEncode(string? normalized)
    {
        if (string.IsNullOrEmpty(normalized) || normalized.Length > MaxLength)
            return false;

        foreach (var ch in normalized)
        {
            if (ch is < (char)32 or > (char)126)
                return false;
        }

        return true;
    }
}
