using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Shared.Services;
using AlMuhasib.UI.Services.InvoiceDesign;

namespace AlMuhasib.UI.Services;

/// <summary>
/// Wraps Excel export operations and records saved file paths for Open Recent.
/// </summary>
public sealed class TrackingExportService : IExportService
{
    private readonly ExcelExportService _inner;
    private readonly IRecentExcelExportService _recentExcel;
    private readonly InvoiceDesignLivePrintService _designedPrint;

    public TrackingExportService(
        ExcelExportService inner,
        IRecentExcelExportService recentExcel,
        InvoiceDesignLivePrintService designedPrint)
    {
        _inner = inner;
        _recentExcel = recentExcel;
        _designedPrint = designedPrint;
    }

    public byte[] ExportToExcel<T>(IEnumerable<T> data, string sheetName = "Sheet1") =>
        _inner.ExportToExcel(data, sheetName);

    public async Task ExportToExcelFileAsync<T>(IEnumerable<T> data, string filePath, string sheetName = "Sheet1")
    {
        await _inner.ExportToExcelFileAsync(data, filePath, sheetName);
        _recentExcel.RecordExport(filePath, sheetName);
    }

    public void ExportToExcel(
        string filePath,
        string sheetName,
        string[] columns,
        IList<object[]> rows,
        bool adjustToContents = true)
    {
        _inner.ExportToExcel(filePath, sheetName, columns, rows, adjustToContents);
        _recentExcel.RecordExport(filePath, sheetName);
    }

    public void ExportToExcel(
        string filePath,
        IReadOnlyList<(string SheetName, string[] Columns, IList<object[]> Rows)> sheets,
        bool adjustToContents = true)
    {
        _inner.ExportToExcel(filePath, sheets, adjustToContents);
        var label = sheets.Count > 0 ? sheets[0].SheetName : "Excel";
        _recentExcel.RecordExport(filePath, label);
    }

    public void PrintTable(string title, string[] columns, IList<object[]> rows, IList<string>? summaryLines = null) =>
        _inner.PrintTable(title, columns, rows, summaryLines);

    public void PrintInvoice(InvoicePrintModel model)
    {
        PrintPreferences.Load();
        if (model.IsGoldInvoice)
        {
            if (PosReceiptPaperSizes.IsThermal(PrintPreferences.GoldReceiptPaperSize))
            {
                _inner.PrintThermalReceipt(
                    model,
                    PrintPreferences.GoldReceiptPaperSize,
                    PrintPreferences.PreferredPrinter,
                    PrintPreferences.ShowPrintPreview);
                return;
            }
        }

        if (string.IsNullOrWhiteSpace(model.A4TemplateId))
            model.A4TemplateId = A4InvoiceTemplates.Normalize(PrintPreferences.A4InvoiceTemplate);
        if (model.IsCustomsTransportInvoice)
            model.PaperSize = InvoicePaperSizes.A4;
        else if (model.IsCustomsDailyInvoice)
            model.PaperSize = InvoicePaperSizes.A4Landscape;
        else if (string.IsNullOrWhiteSpace(model.PaperSize))
            model.PaperSize = InvoicePaperSizes.Normalize(PrintPreferences.PaperSize);

        if (InvoiceDesignLivePrintService.ShouldUseDesignedTemplate(model) && _designedPrint.TryPrint(model))
            return;

        _inner.PrintInvoice(model);
    }

    public string ExportInvoiceToPdf(InvoicePrintModel model)
    {
        PrintPreferences.Load();
        if (string.IsNullOrWhiteSpace(model.A4TemplateId))
            model.A4TemplateId = A4InvoiceTemplates.Normalize(PrintPreferences.A4InvoiceTemplate);
        if (model.IsCustomsTransportInvoice)
            model.PaperSize = InvoicePaperSizes.A4;
        else if (model.IsCustomsDailyInvoice)
            model.PaperSize = InvoicePaperSizes.A4Landscape;
        else if (string.IsNullOrWhiteSpace(model.PaperSize))
            model.PaperSize = InvoicePaperSizes.Normalize(PrintPreferences.PaperSize);

        if (InvoiceDesignLivePrintService.ShouldUseDesignedTemplate(model))
        {
            var designedPath = _designedPrint.TryExportPdf(model);
            if (!string.IsNullOrWhiteSpace(designedPath))
                return designedPath;
        }

        return _inner.ExportInvoiceToPdf(model);
    }

    public string ExportInstallmentPaymentReceiptToPdf(InstallmentPaymentReceiptPrintModel model) =>
        _inner.ExportInstallmentPaymentReceiptToPdf(model);

    public void PrintVoucher(VoucherPrintModel model) =>
        _inner.PrintVoucher(model);

    public string ExportVoucherToPdf(VoucherPrintModel model) =>
        _inner.ExportVoucherToPdf(model);

    public string ExportInvestorTransactionToPdf(InvestorTransactionPrintModel model) =>
        _inner.ExportInvestorTransactionToPdf(model);

    public string ExportStatementToPdf(StatementPrintModel model) =>
        _inner.ExportStatementToPdf(model);

    public void PrintStatement(StatementPrintModel model) =>
        _inner.PrintStatement(model);

    public void PrintThermalReceipt(InvoicePrintModel model) =>
        PrintThermalReceipt(model, silent: false);

    public void PrintThermalReceipt(InvoicePrintModel model, bool silent)
    {
        PrintPreferences.Load();
        var paperSize = model.IsGoldInvoice
            ? PrintPreferences.GoldReceiptPaperSize
            : PrintPreferences.PosReceiptPaperSize;
        var showPreview = !silent && PrintPreferences.ShowPrintPreview;

        // POS/Gold A4: use the same themed invoice layout as sales invoices
        if (!PosReceiptPaperSizes.IsThermal(paperSize))
        {
            if (string.IsNullOrWhiteSpace(model.Title))
                model.Title = model.IsGoldInvoice ? "فاتورة ذهب" : "فاتورة بيع سريع";
            if (string.IsNullOrWhiteSpace(model.A4TemplateId))
                model.A4TemplateId = A4InvoiceTemplates.Normalize(PrintPreferences.A4InvoiceTemplate);
            if (string.IsNullOrWhiteSpace(model.PaperSize))
                model.PaperSize = InvoicePaperSizes.Normalize(PrintPreferences.PaperSize);
            _inner.PrintInvoice(model, PrintPreferences.PreferredPrinter, showPreview);
            return;
        }

        _inner.PrintThermalReceipt(
            model,
            paperSize,
            PrintPreferences.PreferredPrinter,
            showPreview);
    }

    public string ExportInstallmentContractToPdf(InvoicePrintModel model) =>
        _inner.ExportInstallmentContractToPdf(model);

    public void PrintInstallmentSchedule(InvoicePrintModel model) =>
        _inner.PrintInstallmentSchedule(model);

    public void PrintInstallmentPlanDetail(InstallmentPlanDetailPrintModel model) =>
        _inner.PrintInstallmentPlanDetail(model);

    public void PrintInstallmentMultiPlanDetail(IReadOnlyList<InstallmentPlanDetailPrintModel> plans, string title) =>
        _inner.PrintInstallmentMultiPlanDetail(plans, title);

    public void PrintInstallmentPlansSummary(InstallmentPlansSummaryPrintModel model) =>
        _inner.PrintInstallmentPlansSummary(model);
}
