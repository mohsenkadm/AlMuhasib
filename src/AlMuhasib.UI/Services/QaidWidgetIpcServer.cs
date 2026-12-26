using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Windows;
using AlMuhasib.UI.ViewModels;
using MaterialDesignThemes.Wpf;
using Qaid.Widgets.Config;

namespace AlMuhasib.UI.Services;

public sealed class QaidWidgetIpcServer : IDisposable
{
    private readonly MainWindowViewModel _mainVm;
    private CancellationTokenSource? _cts;

    public QaidWidgetIpcServer(MainWindowViewModel mainVm) => _mainVm = mainVm;

    public void Start()
    {
        _cts = new CancellationTokenSource();
        _ = Task.Run(() => ListenAsync(_cts.Token));
    }

    public async Task OpenScreenAsync(string screen)
    {
        await Application.Current.Dispatcher.InvokeAsync(async () =>
        {
            var (type, title, icon, permission) = Resolve(screen);
            if (type is null)
                return;
            if (string.Equals(screen, "SalesReturn", StringComparison.OrdinalIgnoreCase))
                InvoiceNavigationBridge.PendingSalesReturnMode = true;
            if (string.Equals(screen, "PurchaseReturn", StringComparison.OrdinalIgnoreCase))
                InvoiceNavigationBridge.PendingPurchaseReturnMode = true;
            if (string.Equals(screen, "PriceQuote", StringComparison.OrdinalIgnoreCase))
                InvoiceNavigationBridge.PendingQuoteMode = true;

            var activateIfExists = !string.Equals(screen, "SaleInvoice", StringComparison.OrdinalIgnoreCase)
                                   && !string.Equals(screen, "PurchaseInvoice", StringComparison.OrdinalIgnoreCase)
                                   && !string.Equals(screen, "InstallmentInvoice", StringComparison.OrdinalIgnoreCase);
            await _mainVm.OpenTabAsync(type, title, icon, activateIfExists, permission);
            if (Application.Current.MainWindow is Window window)
            {
                if (window.WindowState == WindowState.Minimized)
                    window.WindowState = WindowState.Maximized;
                window.Activate();
            }
        }).Task.Unwrap();
    }

    public void Dispose()
    {
        _cts?.Cancel();
        _cts?.Dispose();
    }

    private async Task ListenAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(WidgetPaths.QaidPipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                await server.WaitForConnectionAsync(ct);
                using var reader = new StreamReader(server, Encoding.UTF8);
                var screen = (await reader.ReadToEndAsync(ct)).Trim();
                if (!string.IsNullOrWhiteSpace(screen))
                    await OpenScreenAsync(screen);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                await Task.Delay(400, ct);
            }
        }
    }

    private static (Type? Type, string Title, PackIconKind Icon, string Permission) Resolve(string screen) => screen switch
    {
        "CashierPos" => (typeof(PosQuickSaleViewModel), "بيع سريع (POS)", PackIconKind.PointOfSale, "CashierPos"),
        "SaleInvoice" => (typeof(SalesInvoiceViewModel), "فاتورة مبيعات", PackIconKind.CashRegister, "SaleInvoice"),
        "PurchaseInvoice" => (typeof(PurchaseInvoiceViewModel), "فاتورة مشتريات", PackIconKind.CartArrowDown, "PurchaseInvoice"),
        "Products" => (typeof(ProductsViewModel), "المنتجات", PackIconKind.PackageVariant, "Products"),
        "Customers" => (typeof(CustomersViewModel), "العملاء", PackIconKind.AccountMultiple, "Customers"),
        "Vouchers" => (typeof(VouchersViewModel), "السندات", PackIconKind.Cash, "Vouchers"),
        "Reports" => (typeof(SalesReportViewModel), "التقارير", PackIconKind.ChartBox, "Reports"),
        "Warehouses" => (typeof(WarehousesViewModel), "المخازن ونقل المخازن", PackIconKind.Warehouse, "Warehouses"),
        "DesktopWidgets" => (typeof(DesktopWidgetsViewModel), "إدارة ودجات سطح المكتب", PackIconKind.Widgets, ScreenPermissionRegistryDesktop),
        "CustomerFollowUps" => (typeof(CustomerFollowUpsViewModel), "متابعات الزبائن", PackIconKind.CalendarAlert, "CustomerFollowUps"),
        "MinimumQuantityReport" => (typeof(MinimumQuantityReportViewModel), "تقرير كميات الحد الأدنى", PackIconKind.Alert, "MinimumQuantityReport"),
        "CashAndBank" => (typeof(CashBankViewModel), "القاصات والمصرف", PackIconKind.Safe, "CashAndBank"),
        "Expenses" => (typeof(ExpenseViewModel), "المصاريف", PackIconKind.CashMinus, "Expenses"),
        "OtherIncome" => (typeof(OtherIncomeViewModel), "الإيرادات الأخرى", PackIconKind.CashPlus, "OtherIncome"),
        "Installments" => (typeof(InstallmentsViewModel), "الأقساط", PackIconKind.CalendarClock, "Installments"),
        "Dashboard" => (typeof(DashboardViewModel), "لوحة التحكم", PackIconKind.ViewDashboard, "Dashboard"),
        "SalesReturn" => (typeof(SalesInvoiceViewModel), "مرتجع مبيعات", PackIconKind.KeyboardReturn, "SalesReturn"),
        "PurchaseReturn" => (typeof(PurchaseInvoiceViewModel), "مرتجع مشتريات", PackIconKind.KeyboardReturn, "PurchaseReturn"),
        "PriceQuote" => (typeof(SalesInvoiceViewModel), "فاتورة عرض سعر", PackIconKind.FileDocumentOutline, "PriceQuote"),
        "Suppliers" => (typeof(SuppliersViewModel), "الموردون", PackIconKind.Factory, "Suppliers"),
        "InstallmentInvoice" => (typeof(InstallmentInvoiceViewModel), "فاتورة أقساط", PackIconKind.CalendarClock, "InstallmentInvoice"),
        "StockAdjustment" => (typeof(StockAdjustmentViewModel), "تسوية مخزنية", PackIconKind.TuneVerticalVariant, "StockAdjustment"),
        "BarcodePrinting" => (typeof(BarcodePrintingViewModel), "طباعة الباركودات", PackIconKind.Barcode, "BarcodePrinting"),
        "BarcodePriceCheck" => (typeof(BarcodePriceCheckViewModel), "فحص السعر بالباركود", PackIconKind.BarcodeScan, "BarcodePriceCheck"),
        "SalesReport" => (typeof(SalesReportViewModel), "تقرير المبيعات", PackIconKind.CashRegister, "Reports"),
        "ProfitReport" => (typeof(ProfitReportViewModel), "تقرير الأرباح", PackIconKind.TrendingUp, "Reports"),
        "CustomerStatement" => (typeof(CustomerStatementViewModel), "كشف حساب عميل", PackIconKind.AccountCash, "Reports"),
        "DailyOperationsReport" => (typeof(DailyOperationsReportViewModel), "التقرير اليومي", PackIconKind.ClipboardTextClock, "DailyOperationsReport"),
        "ProfitAndLossReport" => (typeof(ProfitAndLossReportViewModel), "أرباح وخسائر", PackIconKind.ChartLine, "Reports"),
        "Maintenance" => (typeof(MaintenanceViewModel), "صيانة الأجهزة", PackIconKind.CellphoneCog, "Maintenance"),
        "Employees" => (typeof(EmployeesViewModel), "الموظفون", PackIconKind.BadgeAccountHorizontal, "Employees"),
        _ => (null, screen, PackIconKind.Widgets, screen)
    };

    private const string ScreenPermissionRegistryDesktop = "DesktopWidgets";
}
