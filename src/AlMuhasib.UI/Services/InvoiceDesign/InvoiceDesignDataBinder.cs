using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.UI.Models.InvoiceDesign;

namespace AlMuhasib.UI.Services.InvoiceDesign;

public static class InvoiceDesignDataBinder
{
    public static InvoiceDesignTemplate Bind(InvoiceDesignTemplate source, InvoicePrintModel model)
    {
        var template = source.Clone();
        template.Id = source.Id;
        template.Name = source.Name;
        template.IsDefault = source.IsDefault;
        template.IsSystemDefault = source.IsSystemDefault;
        template.BrandingMode = source.BrandingMode;
        template.Page = source.Page.Clone();

        foreach (var el in template.Elements)
        {
            if (PrintBrandingDesignBridge.IsBrandingBand(el))
                continue;

            if (el.Type is DesignElementType.PlaceholderField or DesignElementType.TotalsField
                or DesignElementType.MultilineText or DesignElementType.Barcode or DesignElementType.QrCode
                or DesignElementType.Text or DesignElementType.Heading or DesignElementType.Subheading)
            {
                el.Text = ResolveField(el.FieldKey, el.Text, model);
            }
        }

        ExpandTableForItems(template, model);
        return template;
    }

    public static string ResolveField(string? fieldKey, string fallback, InvoicePrintModel model)
    {
        if (string.IsNullOrWhiteSpace(fieldKey))
            return fallback;

        var value = fieldKey switch
        {
            "InvoiceNumber" => NullDash(model.InvoiceNumber),
            "InvoiceDate" => model.Date.ToString("yyyy/MM/dd"),
            "InvoiceType" => NullDash(model.Title),
            "EmployeeName" => NullDash(model.SalesRepresentativeName),
            "Currency" => NullDash(model.CurrencyLabel),
            "Notes" => string.IsNullOrWhiteSpace(model.Notes) ? string.Empty : "ملاحظة: " + model.Notes.Trim(),
            "CustomerName" => NullDash(model.PartyName),
            "CustomerPhone" => NullDash(model.PartyPhone),
            "CustomerAddress" => NullDash(model.PartyAddress),
            "PaymentMethod" => NullDash(model.PaymentMethod),
            "WarehouseName" => NullDash(model.WarehouseName),
            "SalesBarcode" => NullDash(model.SalesBarcode ?? model.InvoiceNumber),
            "Subtotal" => Money(model.Subtotal, model.CurrencyLabel),
            "DiscountTotal" => Money(model.DiscountAmount, model.CurrencyLabel),
            "Tax" => Money(model.TaxAmount, model.CurrencyLabel),
            "GrandTotal" => Money(model.GrandTotal, model.CurrencyLabel),
            "PaidAmount" => Money(model.PaidAmount, model.CurrencyLabel),
            "RemainingAmount" => Money(model.RemainingAmount, model.CurrencyLabel),
            _ => null
        };

        if (value is null)
            return DummyInvoicePreviewData.Resolve(fieldKey, fallback);

        if (fieldKey == "Notes" && string.IsNullOrWhiteSpace(model.Notes))
            return string.Empty;

        return DummyInvoicePreviewData.KeepLabel(fallback, value);
    }

    public static IReadOnlyList<InvoiceDesignTableRow> GetTableRows(InvoicePrintModel? model)
    {
        if (model is null)
        {
            return DummyInvoicePreviewData.Lines
                .Select((line, i) => new InvoiceDesignTableRow(
                    (i + 1).ToString(),
                    line.Description,
                    line.Unit,
                    line.Quantity,
                    line.Price,
                    line.Discount,
                    line.LineTotal,
                    string.IsNullOrWhiteSpace(line.Warehouse) ? "المخزن الرئيسي" : line.Warehouse))
                .ToList();
        }

        if (model.Items.Count == 0)
            return [new InvoiceDesignTableRow("—", "لا توجد بنود", "", "", "", "", "", "")];

        return model.Items.Select(item => new InvoiceDesignTableRow(
            item.Number.ToString(),
            item.ItemName,
            string.IsNullOrWhiteSpace(item.UnitName) ? "—" : item.UnitName.Trim(),
            FormatNumber(item.Quantity),
            model.HideAmounts ? "" : FormatNumber(item.UnitPrice),
            model.HideAmounts ? "" : FormatNumber(item.DiscountPercent),
            model.HideAmounts ? "" : FormatNumber(item.TotalPrice),
            string.IsNullOrWhiteSpace(item.WarehouseName) ? "—" : item.WarehouseName)).ToList();
    }

    private static void ExpandTableForItems(InvoiceDesignTemplate template, InvoicePrintModel model)
    {
        var table = template.Elements.FirstOrDefault(e => e.Type == DesignElementType.ItemsTable);
        if (table is null)
            return;

        var rows = Math.Max(1, model.Items.Count);
        var header = table.ShowTableHeader ? 28.0 : 0;
        var needed = header + rows * 24.0 + 8;
        if (needed <= table.Height)
            return;

        var delta = needed - table.Height;
        var tableBottom = table.Y + table.Height;
        table.Height = needed;

        foreach (var el in template.Elements)
        {
            if (ReferenceEquals(el, table) || PrintBrandingDesignBridge.IsBrandingBand(el))
                continue;
            if (el.Y >= tableBottom - 1)
                el.Y += delta;
        }
    }

    private static string NullDash(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "—" : value.Trim();

    private static string Money(decimal value, string? currency)
    {
        var unit = string.IsNullOrWhiteSpace(currency) ? "د.ع" : currency;
        return $"{FormatNumber(value)} {unit}";
    }

    private static string FormatNumber(decimal value) =>
        value == decimal.Truncate(value) ? value.ToString("N0") : value.ToString("N2");
}

public sealed record InvoiceDesignTableRow(
    string Number,
    string Description,
    string Unit,
    string Quantity,
    string Price,
    string Discount,
    string LineTotal,
    string Warehouse);
