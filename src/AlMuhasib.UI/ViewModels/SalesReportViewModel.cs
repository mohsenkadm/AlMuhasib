using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Threading;
using AlMuhasib.Core;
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

public partial class SalesReportViewModel : ReportViewModelBase
{
    private readonly IInvoiceService _invoiceService;
    private readonly IWhatsAppShareService _whatsAppShare;
    private readonly IFeatureFlagService _featureFlags;
    private readonly IShowroomSaleContractPrintService _showroomContractPrint;

    // Stats
    [ObservableProperty] private string _totalSales = "0";
    [ObservableProperty] private string _totalSalesUsd = "0";
    [ObservableProperty] private bool _showTotalSalesUsd;
    [ObservableProperty] private string _cashSales = "0";
    [ObservableProperty] private string _creditSales = "0";
    [ObservableProperty] private string _installmentSales = "0";
    [ObservableProperty] private string _invoiceCount = "0";
    [ObservableProperty] private string _averageInvoice = "0";
    [ObservableProperty] private string _todaySales = "0";
    [ObservableProperty] private string _todaySalesUsd = "0";
    [ObservableProperty] private bool _showTodaySalesUsd;
    [ObservableProperty] private string _totalCompanyFees = "0";

    // Filters
    [ObservableProperty] private Customer? _selectedCustomer;
    [ObservableProperty] private string _customerSearchText = string.Empty;
    [ObservableProperty] private int? _selectedWarehouseId;
    [ObservableProperty] private PaymentMethodItem? _selectedPaymentMethodItem;
    public ObservableCollection<Customer> Customers { get; } = [];
    public ObservableCollection<Customer> FilteredCustomers { get; } = [];
    public ObservableCollection<Warehouse> Warehouses { get; } = [];

    // Chart
    [ObservableProperty] private ISeries[] _dailySeries = [];
    [ObservableProperty] private Axis[] _dailyXAxes = [];
    [ObservableProperty] private Axis[] _dailyYAxes = [];

    // Data
    private List<SalesReportRow> _allRows = [];
    public ObservableCollection<SalesReportRow> Rows { get; } = [];

    // Payment dialog
    [ObservableProperty] private bool _isPaymentDialogOpen;
    [ObservableProperty] private decimal _paymentAmount;
    [ObservableProperty] private CashBox? _paymentCashBox;
    [ObservableProperty] private SalesReportRow? _paymentTargetRow;
    public ObservableCollection<CashBox> CashBoxes { get; } = [];

    [ObservableProperty] private bool _canSettleCreditInvoices = true;
    [ObservableProperty] private bool _showCarShowroomContractPrint;
    [ObservableProperty] private bool _showMobileShopColumns;

    public SalesReportViewModel(IReportService reportService, IUnitOfWork unitOfWork,
        IExportService exportService, ICurrentUserService currentUserService,
        IInvoiceService invoiceService, IWhatsAppShareService whatsAppShare,
        IFeatureFlagService featureFlags,
        IShowroomSaleContractPrintService showroomContractPrint)
        : base(reportService, unitOfWork, exportService, currentUserService)
    {
        _invoiceService = invoiceService;
        _whatsAppShare = whatsAppShare;
        _featureFlags = featureFlags;
        _showroomContractPrint = showroomContractPrint;
        PageTitle = "تقرير المبيعات";
        InitReportActionServices(invoiceService);
        RegisterThemeChartReload(LoadDataAsync);
        RefreshFeatureFlags();
        _featureFlags.FlagsChanged += OnFeatureFlagsChanged;
    }

    private void OnFeatureFlagsChanged(object? sender, EventArgs e) =>
        Application.Current?.Dispatcher.Invoke(RefreshFeatureFlags);

    private void RefreshFeatureFlags()
    {
        CanSettleCreditInvoices = _featureFlags.SettleCreditInvoicesInReports;
        ShowCarShowroomContractPrint = _featureFlags.CarShowroom;
        ShowMobileShopColumns = _featureFlags.TemplateMobileShop;
    }

    public override async Task InitializeAsync()
    {
        LoadPermissions(_currentUserService, "Reports");
        await LoadFiltersAsync();
        await LoadDataAsync();
    }

    private async Task LoadFiltersAsync()
    {
        Customers.Clear();
        FilteredCustomers.Clear();
        foreach (var c in (await _unitOfWork.Customers.GetAllAsync()).OrderBy(c => c.Name))
        {
            Customers.Add(c);
            FilteredCustomers.Add(c);
        }
        var warehouses = await _unitOfWork.Warehouses.GetAllAsync();
        foreach (var w in warehouses) Warehouses.Add(w);
        var cashBoxes = await _unitOfWork.CashBoxes.GetAllAsync();
        foreach (var cb in cashBoxes) CashBoxes.Add(cb);
    }

    partial void OnSelectedCustomerChanged(Customer? value)
    {
        if (value is not null)
            CustomerSearchText = value.Name;
    }

    partial void OnCustomerSearchTextChanged(string value)
    {
        if (SelectedCustomer is not null && SelectedCustomer.Name == value)
            return;

        SelectedCustomer = null;
        CustomerComboBoxFilter.Apply(Customers, FilteredCustomers, value);
    }

    [RelayCommand]
    private async Task LoadDataAsync()
    {
        try
        {
            IsBusy = true;
            var result = await _reportService.GetSalesReportAsync(DateFrom, DateTo, SelectedCustomer?.Id, _selectedPaymentMethodItem?.Value, _selectedWarehouseId);

            TotalSales = FormatCurrency(result.TotalSales);
            ShowTotalSalesUsd = result.TotalSalesUsd != 0;
            TotalSalesUsd = ShowTotalSalesUsd
                ? FormatCurrency(result.TotalSalesUsd, AccountingCurrency.USD)
                : "0";
            CashSales = FormatCurrency(result.CashSales);
            CreditSales = FormatCurrency(result.CreditSales);
            InstallmentSales = FormatCurrency(result.InstallmentSales);
            InvoiceCount = result.InvoiceCount.ToString("N0");
            AverageInvoice = FormatCurrency(result.AverageInvoice);
            TodaySales = FormatCurrency(result.TodaySales);
            ShowTodaySalesUsd = result.TodaySalesUsd != 0;
            TodaySalesUsd = ShowTodaySalesUsd
                ? FormatCurrency(result.TodaySalesUsd, AccountingCurrency.USD)
                : "0";
            TotalCompanyFees = FormatCurrency(result.TotalCompanyFees);

            // Chart
            if (result.DailyChart.Count > 0)
            {
                DailySeries = [ChartThemeConfig.Line(result.DailyChart.Select(d => d.Amount).ToArray(), "المبيعات", 0)];
                DailyXAxes = [ChartThemeConfig.CreateXAxis(result.DailyChart.Select(d => d.Date.ToString("MM/dd")).ToArray())];
                DailyYAxes = [ChartThemeConfig.CreateYAxis()];
            }

            _allRows = result.Rows;
            CurrentPage = 1;
            OnPageChanged();
        }
        catch (Exception ex) { BeautifulMessageDialog.ShowError(ex.Message); }
        finally { IsBusy = false; }
    }

    protected override void OnPageChanged() => UpdatePaginationWithFilters(_allRows, Rows);

    // ── Action Commands ─────────────────────────────────────

    [RelayCommand]
    private async Task ViewDetails(SalesReportRow? row)
    {
        if (row is null) return;
        try
        {
            var invoice = await _invoiceService.GetByIdWithDetailsAsync(row.InvoiceId);
            if (invoice is null) { BeautifulMessageDialog.ShowWarning("الفاتورة غير موجودة"); return; }

            InvoiceDetailDialog.Show(invoice, row.PaymentMethod, row.CompanyFeeAmount > 0 ? row.CompanyFeeAmount : null);
        }
        catch (Exception ex) { BeautifulMessageDialog.ShowError(ex.Message); }
    }

    [RelayCommand]
    private async Task PrintRow(SalesReportRow? row)
    {
        if (row is null) return;
        try
        {
            var model = await BuildSalesInvoicePrintModelAsync(row);
            if (model is null) return;
            _exportService.PrintInvoice(model);
        }
        catch (Exception ex) { BeautifulMessageDialog.ShowError(ex.Message); }
    }

    [RelayCommand]
    private async Task PrintCarContractRow(SalesReportRow? row)
    {
        if (row is null || !ShowCarShowroomContractPrint || row.IsReturn) return;
        try
        {
            var invoice = await _invoiceService.GetByIdWithDetailsAsync(row.InvoiceId);
            if (invoice is null)
            {
                BeautifulMessageDialog.ShowWarning("الفاتورة غير موجودة");
                return;
            }

            if (invoice.InvoiceType is not (InvoiceType.Sale or InvoiceType.Installment))
            {
                BeautifulMessageDialog.ShowWarning("طباعة عقد المعرض متاحة لفواتير المبيعات فقط");
                return;
            }

            var products = await _unitOfWork.Products.GetAllAsync();
            var model = ShowroomSaleContractPrintModelFactory.FromInvoice(invoice, products);
            _showroomContractPrint.PrintContract(model);
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError($"تعذّرت طباعة العقد: {ex.Message}");
        }
    }

    [RelayCommand]
    private async Task SendWhatsAppRow(SalesReportRow? row)
    {
        if (row is null) return;
        try
        {
            var invoice = await _invoiceService.GetByIdWithDetailsAsync(row.InvoiceId);
            if (invoice is null) { BeautifulMessageDialog.ShowWarning("الفاتورة غير موجودة"); return; }

            var model = BuildSalesInvoicePrintModel(invoice, row);
            _whatsAppShare.ShareInvoice(
                model,
                invoice.Customer?.Phone,
                invoice.Customer?.Name ?? model.PartyName);
        }
        catch (Exception ex) { BeautifulMessageDialog.ShowError(ex.Message); }
    }

    private async Task<InvoicePrintModel?> BuildSalesInvoicePrintModelAsync(SalesReportRow row)
    {
        var invoice = await _invoiceService.GetByIdWithDetailsAsync(row.InvoiceId);
        if (invoice is null)
        {
            BeautifulMessageDialog.ShowWarning("الفاتورة غير موجودة");
            return null;
        }

        return BuildSalesInvoicePrintModel(invoice, row);
    }

    private static InvoicePrintModel BuildSalesInvoicePrintModel(Invoice invoice, SalesReportRow row)
    {
        var paidAmount = invoice.PaymentMethod == PaymentMethod.Cash
            ? invoice.NetAmount
            : Math.Clamp(invoice.PaidAmount, 0m, invoice.NetAmount);
        var remainingAmount = invoice.PaymentMethod == PaymentMethod.Cash
            ? 0m
            : Math.Max(0m, invoice.RemainingAmount != 0 ? invoice.RemainingAmount : invoice.NetAmount - paidAmount);

        var model = new InvoicePrintModel
        {
            Title = invoice.InvoiceType == InvoiceType.Installment ? "فاتورة أقساط" : "فاتورة مبيعات",
            InvoiceNumber = invoice.InvoiceNumber,
            SalesBarcode = invoice.InvoiceType == InvoiceType.Sale
                ? SalesInvoiceBarcode.Encode(invoice.InvoiceNumber)
                : null,
            Date = invoice.Date,
            CreditDueDate = invoice.CreditDueDate,
            PartyLabel = "العميل",
            PartyName = invoice.Customer is null
                ? "—"
                : CustomerDisplayHelper.FormatDisplayName(invoice.Customer.Name, invoice.Customer.FileNumber),
            PartyPhone = invoice.Customer?.Phone,
            PartyAddress = invoice.Customer?.Address,
            DriverName = invoice.Driver?.Name,
            SalesRepresentativeName = invoice.SalesRepresentative?.Name,
            SalesRepresentativePhone = invoice.SalesRepresentative?.Phone,
            WarehouseName = invoice.Warehouse?.Name ?? "—",
            PaymentMethod = row.PaymentMethod,
            Notes = invoice.Notes,
            Subtotal = invoice.TotalAmount,
            RoundingAmount = invoice.RoundingAmount,
            TransportFeeAmount = invoice.TransportFeeAmount,
            DiscountAmount = invoice.DiscountAmount,
            PaidAmount = paidAmount,
            RemainingAmount = remainingAmount,
            GrandTotal = invoice.NetAmount,
            CompanyFeeAmount = row.CompanyFeeAmount > 0 ? row.CompanyFeeAmount : null,
            CurrencyLabel = AccountingCurrencyHelper.GetLabel(invoice.Currency),
            UseSalesCardLayout = invoice.InvoiceType is not InvoiceType.Installment,
            Items = invoice.Items.Select((item, i) => new InvoicePrintItem
            {
                Number = i + 1,
                ItemName = InvoiceCustomFieldsHelper.FormatItemDisplayName(
                    item.ItemName,
                    item.CustomFieldsJson),
                Quantity = item.Quantity,
                UnitPrice = item.UnitPrice,
                TotalPrice = item.TotalPrice,
                DiscountPercent = item.DiscountPercent,
                DiscountAmount = item.DiscountAmount,
                WarehouseName = item.Warehouse?.Name ?? invoice.Warehouse?.Name,
                UnitName = InvoiceCustomFieldsHelper.GetUnitName(item.CustomFieldsJson)
            }).ToList()
        };

        if (invoice.InstallmentPlans.Count > 0)
        {
            var plan = invoice.InstallmentPlans.First();
            model.NumberOfInstallments = plan.NumberOfInstallments;
            model.InstallmentAmount = plan.InstallmentAmount;
            if (plan.CompanyFeeAmount > 0)
                model.CompanyFeeAmount = plan.CompanyFeeAmount;
            model.FileNumber = plan.FileNumber;
            model.Schedule = plan.Installments.OrderBy(ins => ins.DueDate).Select((ins, idx) => new InstallmentPrintRow
            {
                Number = idx + 1,
                DueDate = ins.DueDate,
                Amount = ins.Amount
            }).ToList();
        }

        return model;
    }

    [RelayCommand]
    private async Task ReturnInvoice(SalesReportRow? row)
    {
        if (row is null || row.IsReturn) return;
        if (!BeautifulMessageDialog.ShowConfirm(
                $"إنشاء فاتورة مرتجع من الفاتورة {row.InvoiceNumber}؟\nستُعاد الكميات إلى المخزن بكميات سالبة."))
            return;

        if (InvoiceNavigationBridge.ReturnSalesInvoiceAsync is null)
        {
            BeautifulMessageDialog.ShowWarning("تعذر فتح شاشة المرتجع");
            return;
        }

        try
        {
            await InvoiceNavigationBridge.ReturnSalesInvoiceAsync(row.InvoiceId);
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
    }

    [RelayCommand]
    private async Task EditInvoice(SalesReportRow? row)
    {
        if (row is null) return;

        try
        {
            if (row.PaymentMethod == "أقساط")
            {
                if (InvoiceNavigationBridge.EditInstallmentInvoiceAsync is null)
                {
                    BeautifulMessageDialog.ShowWarning("تعذر فتح شاشة فاتورة الأقساط");
                    return;
                }

                await InvoiceNavigationBridge.EditInstallmentInvoiceAsync(row.InvoiceId);
                return;
            }

            if (InvoiceNavigationBridge.EditSalesInvoiceAsync is null)
            {
                BeautifulMessageDialog.ShowWarning("تعذر فتح شاشة فاتورة المبيعات");
                return;
            }

            await InvoiceNavigationBridge.EditSalesInvoiceAsync(row.InvoiceId);
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
    }

    [RelayCommand]
    private async Task CopyInvoice(SalesReportRow? row)
    {
        if (row is null) return;
        if (!BeautifulMessageDialog.ShowConfirm(
                $"نسخ بنود الفاتورة {row.InvoiceNumber} إلى فاتورة مبيعات جديدة؟\nسيتم إنشاء رقم فاتورة جديد دون حفظ تلقائي."))
            return;

        if (InvoiceNavigationBridge.CopyToSalesInvoiceAsync is null)
        {
            BeautifulMessageDialog.ShowWarning("تعذر فتح شاشة فاتورة المبيعات");
            return;
        }

        try
        {
            await InvoiceNavigationBridge.CopyToSalesInvoiceAsync(row.InvoiceId);
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
    }

    [RelayCommand]
    private async Task DeleteRow(SalesReportRow? row)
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
    private void OpenPaymentDialog(SalesReportRow? row)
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
        var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "Excel|*.xlsx", FileName = "تقرير_المبيعات.xlsx" };
        if (dlg.ShowDialog() != true) return;
        var cols = ShowMobileShopColumns
            ? new[] { "رقم الفاتورة", "النوع", "التاريخ", "العميل", "المخزن", "طريقة الدفع", "المبلغ", "الخصم", "الصافي", "نسبة الشركة", "المدفوع", "المتبقي", "انتهاء الضمان", "حالة الضمان", "المتبقي للضمان" }
            : new[] { "رقم الفاتورة", "النوع", "التاريخ", "العميل", "المخزن", "طريقة الدفع", "المبلغ", "الخصم", "الصافي", "نسبة الشركة", "المدفوع", "المتبقي" };
        var rows = _allRows.Select(r => ShowMobileShopColumns
            ? new object[]
            {
                r.InvoiceNumber, r.InvoiceTypeLabel, r.Date.ToString("yyyy/MM/dd"), r.CustomerName, r.WarehouseName, r.PaymentMethod,
                r.TotalAmount, r.Discount, r.NetAmount, r.CompanyFeeAmount, r.PaidAmount, r.RemainingAmount,
                r.WarrantyEndDate?.ToString("yyyy/MM/dd") ?? "", r.WarrantyStatusLabel, r.WarrantyRemainingLabel
            }
            : new object[]
            {
                r.InvoiceNumber, r.InvoiceTypeLabel, r.Date.ToString("yyyy/MM/dd"), r.CustomerName, r.WarehouseName, r.PaymentMethod,
                r.TotalAmount, r.Discount, r.NetAmount, r.CompanyFeeAmount, r.PaidAmount, r.RemainingAmount
            }).ToList();
        rows.Add(ShowMobileShopColumns
            ? new object[] { "الإجمالي", "", "", "", "", "", _allRows.Sum(r => r.TotalAmount), _allRows.Sum(r => r.Discount), _allRows.Sum(r => r.NetAmount), _allRows.Sum(r => r.CompanyFeeAmount), _allRows.Sum(r => r.PaidAmount), _allRows.Sum(r => r.RemainingAmount), "", "", "" }
            : new object[] { "الإجمالي", "", "", "", "", "", _allRows.Sum(r => r.TotalAmount), _allRows.Sum(r => r.Discount), _allRows.Sum(r => r.NetAmount), _allRows.Sum(r => r.CompanyFeeAmount), _allRows.Sum(r => r.PaidAmount), _allRows.Sum(r => r.RemainingAmount) });
        _exportService.ExportToExcel(dlg.FileName, "المبيعات", cols, rows);
        BeautifulMessageDialog.ShowSuccess("تم التصدير بنجاح");
    }

    [RelayCommand]
    private async Task PrintAsync()
    {
        try
        {
            IsBusy = true;
            await Dispatcher.Yield(DispatcherPriority.Render);
            var document = SalesReportDocumentBuilder.Build(BuildPrintModel());
            IsBusy = false;
            DocumentPrintHelper.PrintWithPreview(
                document,
                "تقرير المبيعات",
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

    private SalesReportPrintModel BuildPrintModel()
    {
        var warehouseName = SelectedWarehouseId is int wid
            ? Warehouses.FirstOrDefault(w => w.Id == wid)?.Name ?? "كل المخازن"
            : "كل المخازن";

        return new SalesReportPrintModel
        {
            From = DateFrom ?? DateTime.Today,
            To = DateTo ?? DateTime.Today,
            CustomerName = SelectedCustomer?.Name ?? "الكل",
            WarehouseName = warehouseName,
            PaymentMethodName = SelectedPaymentMethodItem?.Label ?? "الكل",
            ShowMobileShopColumns = ShowMobileShopColumns,
            TotalSalesText = TotalSales,
            TotalSalesUsdText = ShowTotalSalesUsd ? TotalSalesUsd : null,
            CashSalesText = CashSales,
            CreditSalesText = CreditSales,
            InstallmentSalesText = InstallmentSales,
            InvoiceCountText = InvoiceCount,
            AverageInvoiceText = AverageInvoice,
            TodaySalesText = TodaySales,
            TotalCompanyFeesText = TotalCompanyFees,
            NetTotalText = FormatCurrency(_allRows.Sum(r => r.NetAmount)),
            RemainingTotalText = FormatCurrency(_allRows.Sum(r => r.RemainingAmount)),
            Rows = _allRows
        };
    }
}
