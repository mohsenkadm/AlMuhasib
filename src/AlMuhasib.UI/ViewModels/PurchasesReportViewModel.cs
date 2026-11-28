using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Threading;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Helpers;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Shared.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using AlMuhasib.UI.Charts;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.Helpers;
using AlMuhasib.UI.Services;

namespace AlMuhasib.UI.ViewModels;

public partial class PurchasesReportViewModel : ReportViewModelBase
{
    private readonly IInvoiceService _invoiceService;
    private readonly IWhatsAppShareService _whatsAppShare;
    private readonly IFeatureFlagService _featureFlags;

    [ObservableProperty] private string _totalPurchases = "0";
    [ObservableProperty] private string _totalPurchasesUsd = "0";
    [ObservableProperty] private bool _showTotalPurchasesUsd;
    [ObservableProperty] private string _invoiceCount = "0";
    [ObservableProperty] private string _averageInvoice = "0";
    [ObservableProperty] private string _todayPurchases = "0";
    [ObservableProperty] private string _todayPurchasesUsd = "0";
    [ObservableProperty] private bool _showTodayPurchasesUsd;

    [ObservableProperty] private int? _selectedSupplierId;
    [ObservableProperty] private int? _selectedWarehouseId;
    [ObservableProperty] private PaymentMethodItem? _selectedPaymentMethodItem;
    public ObservableCollection<Supplier> Suppliers { get; } = [];
    public ObservableCollection<Warehouse> Warehouses { get; } = [];

    [ObservableProperty] private ISeries[] _dailySeries = [];
    [ObservableProperty] private Axis[] _dailyXAxes = [];
    [ObservableProperty] private Axis[] _dailyYAxes = [];
    [ObservableProperty] private ISeries[] _supplierSeries = [];
    [ObservableProperty] private bool _isDailyChartEmpty = true;
    [ObservableProperty] private bool _isSupplierChartEmpty = true;
    [ObservableProperty] private string _dailyChartTitle = "المشتريات اليومية";

    private List<PurchasesReportRow> _allRows = [];
    public ObservableCollection<PurchasesReportRow> Rows { get; } = [];

    // Payment dialog
    [ObservableProperty] private bool _isPaymentDialogOpen;
    [ObservableProperty] private decimal _paymentAmount;
    [ObservableProperty] private CashBox? _paymentCashBox;
    [ObservableProperty] private PurchasesReportRow? _paymentTargetRow;
    public ObservableCollection<CashBox> CashBoxes { get; } = [];

    [ObservableProperty] private bool _canSettleCreditInvoices = true;

    public PurchasesReportViewModel(IReportService reportService, IUnitOfWork unitOfWork,
        IExportService exportService, ICurrentUserService currentUserService,
        IInvoiceService invoiceService, IWhatsAppShareService whatsAppShare,
        IFeatureFlagService featureFlags)
        : base(reportService, unitOfWork, exportService, currentUserService)
    {
        _invoiceService = invoiceService;
        _whatsAppShare = whatsAppShare;
        _featureFlags = featureFlags;
        PageTitle = "تقرير المشتريات";
        InitReportActionServices(invoiceService);
        RegisterThemeChartReload(LoadDataAsync);
        RefreshSettleFeatureFlag();
        _featureFlags.FlagsChanged += OnFeatureFlagsChanged;
    }

    private void OnFeatureFlagsChanged(object? sender, EventArgs e) =>
        Application.Current?.Dispatcher.Invoke(RefreshSettleFeatureFlag);

    private void RefreshSettleFeatureFlag() =>
        CanSettleCreditInvoices = _featureFlags.SettleCreditInvoicesInReports;

    public override async Task InitializeAsync()
    {
        LoadPermissions(_currentUserService, "Reports");
        await LoadFiltersAsync();
        await LoadDataAsync();
    }

    private async Task LoadFiltersAsync()
    {
        var suppliers = await _unitOfWork.Suppliers.GetAllAsync();
        foreach (var s in suppliers) Suppliers.Add(s);
        var warehouses = await _unitOfWork.Warehouses.GetAllAsync();
        foreach (var w in warehouses) Warehouses.Add(w);
        var cashBoxes = await _unitOfWork.CashBoxes.GetAllAsync();
        foreach (var cb in cashBoxes) CashBoxes.Add(cb);
    }

    [RelayCommand]
    private async Task LoadDataAsync()
    {
        try
        {
            IsBusy = true;
            var result = await _reportService.GetPurchasesReportAsync(DateFrom, DateTo, _selectedSupplierId, _selectedWarehouseId, _selectedPaymentMethodItem?.Value);

            TotalPurchases = FormatCurrency(result.TotalPurchases);
            ShowTotalPurchasesUsd = result.TotalPurchasesUsd != 0;
            TotalPurchasesUsd = ShowTotalPurchasesUsd
                ? FormatCurrency(result.TotalPurchasesUsd, AccountingCurrency.USD)
                : "0";
            InvoiceCount = result.InvoiceCount.ToString("N0");
            AverageInvoice = FormatCurrency(result.AverageInvoice);
            TodayPurchases = FormatCurrency(result.TodayPurchases);
            ShowTodayPurchasesUsd = result.TodayPurchasesUsd != 0;
            TodayPurchasesUsd = ShowTodayPurchasesUsd
                ? FormatCurrency(result.TodayPurchasesUsd, AccountingCurrency.USD)
                : "0";

            if (result.DailyChart.Count > 0)
            {
                var suffix = result.DailyChartCurrency == AccountingCurrency.USD ? "$" : "د.ع";
                var hasNegative = result.DailyChart.Any(d => d.Amount < 0);
                // أعمدة أوضح من الخط (تعمل حتى بنقطة يوم واحد)
                DailySeries =
                [
                    ChartThemeConfig.Column(
                        result.DailyChart.Select(d => d.Amount).ToArray(),
                        "المشتريات",
                        3)
                ];
                DailyXAxes =
                [
                    ChartThemeConfig.CreateXAxis(
                        result.DailyChart.Select(d => d.Date.ToString("MM/dd")).ToArray(),
                        rotation: result.DailyChart.Count > 14 ? 45 : 0)
                ];
                DailyYAxes = [ChartThemeConfig.CreateYAxis(suffix, forceNonNegative: !hasNegative)];
                DailyChartTitle = result.DailyChartCurrency == AccountingCurrency.USD
                    ? "المشتريات اليومية ($)"
                    : "المشتريات اليومية (د.ع)";
                IsDailyChartEmpty = false;
            }
            else
            {
                DailySeries = [];
                DailyXAxes = [];
                DailyYAxes = [];
                DailyChartTitle = "المشتريات اليومية";
                IsDailyChartEmpty = true;
            }

            if (result.BySupplierChart.Count > 0)
            {
                SupplierSeries = ChartThemeConfig.PieFromNameAmount(result.BySupplierChart);
                IsSupplierChartEmpty = false;
            }
            else
            {
                SupplierSeries = [];
                IsSupplierChartEmpty = true;
            }

            _allRows = result.Rows;
            CurrentPage = 1;
            UpdatePaginationWithFilters(_allRows, Rows);
        }
        catch (Exception ex) { BeautifulMessageDialog.ShowError(ex.Message); }
        finally { IsBusy = false; }
    }

    protected override void OnPageChanged() => UpdatePaginationWithFilters(_allRows, Rows);

    // ── Action Commands ─────────────────────────────────────

    [RelayCommand]
    private async Task ViewDetails(PurchasesReportRow? row)
    {
        if (row is null) return;
        try
        {
            var invoice = await _invoiceService.GetByIdWithDetailsAsync(row.InvoiceId);
            if (invoice is null) { BeautifulMessageDialog.ShowWarning("الفاتورة غير موجودة"); return; }

            InvoiceDetailDialog.Show(invoice, row.PaymentMethod);
        }
        catch (Exception ex) { BeautifulMessageDialog.ShowError(ex.Message); }
    }

    [RelayCommand]
    private async Task PrintRow(PurchasesReportRow? row)
    {
        if (row is null) return;
        try
        {
            var model = await BuildPurchaseInvoicePrintModelAsync(row);
            if (model is null) return;
            _exportService.PrintInvoice(model);
        }
        catch (Exception ex) { BeautifulMessageDialog.ShowError(ex.Message); }
    }

    [RelayCommand]
    private async Task SendWhatsAppRow(PurchasesReportRow? row)
    {
        if (row is null) return;
        try
        {
            var invoice = await _invoiceService.GetByIdWithDetailsAsync(row.InvoiceId);
            if (invoice is null) { BeautifulMessageDialog.ShowWarning("الفاتورة غير موجودة"); return; }

            var model = BuildPurchaseInvoicePrintModel(invoice, row);
            _whatsAppShare.ShareInvoice(
                model,
                invoice.Supplier?.Phone,
                invoice.Supplier?.Name ?? model.PartyName);
        }
        catch (Exception ex) { BeautifulMessageDialog.ShowError(ex.Message); }
    }

    private async Task<InvoicePrintModel?> BuildPurchaseInvoicePrintModelAsync(PurchasesReportRow row)
    {
        var invoice = await _invoiceService.GetByIdWithDetailsAsync(row.InvoiceId);
        if (invoice is null)
        {
            BeautifulMessageDialog.ShowWarning("الفاتورة غير موجودة");
            return null;
        }

        return BuildPurchaseInvoicePrintModel(invoice, row);
    }

    private static InvoicePrintModel BuildPurchaseInvoicePrintModel(Invoice invoice, PurchasesReportRow row)
    {
        return new InvoicePrintModel
        {
            Title = "فاتورة مشتريات",
            InvoiceNumber = invoice.InvoiceNumber,
            Date = invoice.Date,
            PartyLabel = "المورد",
            PartyName = invoice.Supplier?.Name ?? "—",
            PartyPhone = invoice.Supplier?.Phone,
            WarehouseName = invoice.Warehouse?.Name ?? "—",
            PaymentMethod = row.PaymentMethod,
            Notes = invoice.Notes,
            Subtotal = invoice.TotalAmount,
            RoundingAmount = invoice.RoundingAmount,
            GrandTotal = invoice.NetAmount,
            CurrencyLabel = AccountingCurrencyHelper.GetLabel(invoice.Currency),
            UseSalesCardLayout = true,
            Items = invoice.Items.Select((item, i) => new InvoicePrintItem
            {
                Number = i + 1,
                ItemName = InvoiceCustomFieldsHelper.FormatItemDisplayName(
                    item.ItemName,
                    item.CustomFieldsJson),
                Quantity = item.Quantity,
                UnitPrice = item.UnitPrice,
                TotalPrice = item.TotalPrice
            }).ToList()
        };
    }

    [RelayCommand]
    private async Task EditInvoice(PurchasesReportRow? row)
    {
        if (row is null) return;

        if (InvoiceNavigationBridge.EditPurchaseInvoiceAsync is null)
        {
            BeautifulMessageDialog.ShowWarning("تعذر فتح شاشة فاتورة المشتريات");
            return;
        }

        try
        {
            await InvoiceNavigationBridge.EditPurchaseInvoiceAsync(row.InvoiceId);
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
    }

    [RelayCommand]
    private async Task CopyInvoice(PurchasesReportRow? row)
    {
        if (row is null) return;
        if (!BeautifulMessageDialog.ShowConfirm(
                $"نسخ بنود الفاتورة {row.InvoiceNumber} إلى فاتورة مشتريات جديدة؟\nسيتم إنشاء رقم فاتورة جديد دون حفظ تلقائي."))
            return;

        if (InvoiceNavigationBridge.CopyToPurchaseInvoiceAsync is null)
        {
            BeautifulMessageDialog.ShowWarning("تعذر فتح شاشة فاتورة المشتريات");
            return;
        }

        try
        {
            await InvoiceNavigationBridge.CopyToPurchaseInvoiceAsync(row.InvoiceId);
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
    }

    [RelayCommand]
    private async Task DeleteRow(PurchasesReportRow? row)
    {
        if (row is null) return;
        if (!BeautifulMessageDialog.ShowConfirm($"هل تريد حذف الفاتورة {row.InvoiceNumber}؟")) return;
        try
        {
            IsBusy = true;
            await _invoiceService.DeleteInvoiceAsync(row.InvoiceId);
            BeautifulMessageDialog.ShowSuccess("تم حذف الفاتورة بنجاح");
            await LoadDataAsync();
        }
        catch (Exception ex) { BeautifulMessageDialog.ShowError(ex.Message); }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task ReturnInvoice(PurchasesReportRow? row)
    {
        if (row is null || row.IsReturn) return;
        if (!BeautifulMessageDialog.ShowConfirm(
                $"إنشاء مرتجع مشتريات من الفاتورة {row.InvoiceNumber}؟\nستُخصم الكميات من المخزن."))
            return;

        if (InvoiceNavigationBridge.ReturnPurchaseInvoiceAsync is null)
        {
            BeautifulMessageDialog.ShowWarning("تعذر فتح شاشة مرتجع المشتريات");
            return;
        }

        try
        {
            await InvoiceNavigationBridge.ReturnPurchaseInvoiceAsync(row.InvoiceId);
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
    }

    [RelayCommand]
    private void OpenPaymentDialog(PurchasesReportRow? row)
    {
        if (!CanSettleCreditInvoices || row is null || !row.IsCredit || row.IsCreditPaid) return;
        PaymentTargetRow = row;
        PaymentAmount = row.RemainingAmount;
        PaymentCashBox = CashBoxes.FirstOrDefault();
        IsPaymentDialogOpen = true;
    }

    [RelayCommand]
    private async Task ConfirmPayment()
    {
        if (PaymentTargetRow is null || PaymentCashBox is null) return;
        try
        {
            IsBusy = true;
            await _invoiceService.PayCreditInvoiceAsync(PaymentTargetRow.InvoiceId, PaymentAmount, PaymentCashBox.Id);
            IsPaymentDialogOpen = false;
            BeautifulMessageDialog.ShowSuccess($"تم تسديد {PaymentAmount:N0} د.ع بنجاح");
            await LoadDataAsync();
        }
        catch (Exception ex) { BeautifulMessageDialog.ShowError(ex.Message); }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private void CancelPayment()
    {
        IsPaymentDialogOpen = false;
    }

    [RelayCommand]
    private void ExportToExcel()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "Excel|*.xlsx", FileName = "تقرير_المشتريات.xlsx" };
        if (dlg.ShowDialog() != true) return;
        var cols = new[] { "رقم الفاتورة", "النوع", "التاريخ", "المورد", "المخزن", "طريقة الدفع", "المبلغ", "الخصم", "الصافي", "المدفوع", "المتبقي" };
        var rows = _allRows.Select(r => new object[]
        {
            r.InvoiceNumber, r.InvoiceTypeLabel, r.Date.ToString("yyyy/MM/dd"), r.SupplierName, r.WarehouseName, r.PaymentMethod,
            r.TotalAmount, r.Discount, r.NetAmount, r.PaidAmount, r.RemainingAmount
        }).ToList();
        rows.Add(new object[] { "الإجمالي", "", "", "", "", "", _allRows.Sum(r => r.TotalAmount), _allRows.Sum(r => r.Discount), _allRows.Sum(r => r.NetAmount), _allRows.Sum(r => r.PaidAmount), _allRows.Sum(r => r.RemainingAmount) });
        _exportService.ExportToExcel(dlg.FileName, "المشتريات", cols, rows);
        BeautifulMessageDialog.ShowSuccess("تم التصدير بنجاح");
    }

    [RelayCommand]
    private async Task PrintAsync()
    {
        try
        {
            IsBusy = true;
            await Dispatcher.Yield(DispatcherPriority.Render);
            var document = PurchasesReportDocumentBuilder.Build(BuildPrintModel());
            IsBusy = false;
            DocumentPrintHelper.PrintWithPreview(
                document,
                "تقرير المشتريات",
                InvoicePaperSizes.GetPageSize(InvoicePaperSizes.A4Landscape));
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private PurchasesReportPrintModel BuildPrintModel()
    {
        var supplierName = SelectedSupplierId is int sid
            ? Suppliers.FirstOrDefault(s => s.Id == sid)?.Name ?? "الكل"
            : "الكل";
        var warehouseName = SelectedWarehouseId is int wid
            ? Warehouses.FirstOrDefault(w => w.Id == wid)?.Name ?? "كل المخازن"
            : "كل المخازن";

        return new PurchasesReportPrintModel
        {
            From = DateFrom ?? DateTime.Today,
            To = DateTo ?? DateTime.Today,
            SupplierName = supplierName,
            WarehouseName = warehouseName,
            PaymentMethodName = SelectedPaymentMethodItem?.Label ?? "الكل",
            TotalPurchasesText = TotalPurchases,
            TotalPurchasesUsdText = ShowTotalPurchasesUsd ? TotalPurchasesUsd : null,
            InvoiceCountText = InvoiceCount,
            AverageInvoiceText = AverageInvoice,
            TodayPurchasesText = TodayPurchases,
            TodayPurchasesUsdText = ShowTodayPurchasesUsd ? TodayPurchasesUsd : null,
            NetTotalText = FormatCurrency(_allRows.Sum(r => r.NetAmount)),
            RemainingTotalText = FormatCurrency(_allRows.Sum(r => r.RemainingAmount)),
            Rows = _allRows
        };
    }
}
