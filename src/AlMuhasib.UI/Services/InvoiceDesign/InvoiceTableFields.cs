using AlMuhasib.UI.Models.InvoiceDesign;

namespace AlMuhasib.UI.Services.InvoiceDesign;

/// <summary>حقول بنود الفاتورة التي يمكن ربط عمود الجدول بها.</summary>
public sealed record InvoiceTableField(
    string Key,
    string Label,
    string DefaultHeader,
    double DefaultWidth,
    DesignTextAlignment Alignment);

public static class InvoiceTableFields
{
    public static IReadOnlyList<InvoiceTableField> All { get; } =
    [
        new("Number", "التسلسل", "ت", 40, DesignTextAlignment.Center),
        new("Description", "وصف الصنف", "الوصف", 220, DesignTextAlignment.Right),
        new("Unit", "الوحدة", "الوحدة", 70, DesignTextAlignment.Center),
        new("Quantity", "الكمية", "الكمية", 70, DesignTextAlignment.Center),
        new("Price", "سعر الوحدة", "سعر الوحدة", 110, DesignTextAlignment.Center),
        new("Discount", "الخصم %", "خصم %", 70, DesignTextAlignment.Center),
        new("LineTotal", "الإجمالي", "الإجمالي", 120, DesignTextAlignment.Center),
        new("Warehouse", "المخزن", "المخزن", 100, DesignTextAlignment.Center),
    ];

    public static InvoiceTableField? Find(string? key) =>
        All.FirstOrDefault(f => string.Equals(f.Key, key, StringComparison.OrdinalIgnoreCase));

    public static TableColumnDefinition CreateColumn(InvoiceTableField field) => new()
    {
        Header = field.DefaultHeader,
        FieldKey = field.Key,
        Width = field.DefaultWidth,
        Alignment = field.Alignment
    };

    public static InvoiceTableField NextUnused(IEnumerable<TableColumnDefinition> columns)
    {
        var used = columns
            .Select(c => c.FieldKey)
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return All.FirstOrDefault(f => !used.Contains(f.Key))
               ?? All.First(f => f.Key == "Description");
    }

    public static bool IsDefaultHeader(string? header)
    {
        if (string.IsNullOrWhiteSpace(header) || header.Trim() == "عمود جديد")
            return true;

        return All.Any(f => string.Equals(f.DefaultHeader, header.Trim(), StringComparison.Ordinal));
    }

    public static void ApplyFieldDefaults(TableColumnDefinition column)
    {
        var field = Find(column.FieldKey);
        if (field is null)
            return;

        if (IsDefaultHeader(column.Header))
            column.Header = field.DefaultHeader;

        column.Alignment = field.Alignment;
    }

    public static InvoiceDesignTableRow FromDummy(DummyInvoicePreviewData.DummyLineItem line, int index) =>
        new(
            (index + 1).ToString(),
            line.Description,
            line.Unit,
            line.Quantity,
            line.Price,
            line.Discount,
            line.LineTotal,
            string.IsNullOrWhiteSpace(line.Warehouse) ? "المخزن الرئيسي" : line.Warehouse);

    public static string CellText(string? fieldKey, InvoiceDesignTableRow row)
    {
        var value = fieldKey switch
        {
            "Number" => row.Number,
            "Description" => row.Description,
            "Unit" => row.Unit,
            "Quantity" => row.Quantity,
            "Price" => row.Price,
            "Discount" => row.Discount,
            "LineTotal" => row.LineTotal,
            "Warehouse" => row.Warehouse,
            _ => null
        };

        return string.IsNullOrWhiteSpace(value) ? "—" : value;
    }
}
