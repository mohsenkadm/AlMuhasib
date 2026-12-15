using System.Collections.ObjectModel;
using System.Windows;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Shared.Services;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AlMuhasib.UI.ViewModels;

public partial class CustomerStatementViewModel : ReportViewModelBase
{
    private readonly IWhatsAppShareService _whatsAppShare;
    private readonly IFeatureFlagService _featureFlags;

    [ObservableProperty] private string _customerName = "—";
    [ObservableProperty] private string _totalDebit = "0";
    [ObservableProperty] private string _totalCredit = "0";
    [ObservableProperty] private string _balance = "0";
    [ObservableProperty] private string _balanceUsd = "—";
    [ObservableProperty] private bool _showBalanceUsd;
    [ObservableProperty] private string _transactionCount = "0";
    [ObservableProperty] private string _periodLabel = "جميع الفترات";

    [ObservableProperty] private Customer? _selectedCustomer;
    [ObservableProperty] private string _customerSearchText = string.Empty;

    public ObservableCollection<Customer> Customers { get; } = [];
    public ObservableCollection<Customer> FilteredCustomers { get; } = [];

    private List<CustomerStatementRow> _allRows = [];
    public ObservableCollection<CustomerStatementRow> Rows { get; } = [];

    public CustomerStatementViewModel(IReportService reportService, IUnitOfWork unitOfWork,
        IExportService exportService, ICurrentUserService currentUserService,
        IWhatsAppShareService whatsAppShare, IInvoiceService invoiceService,
        IFeatureFlagService featureFlags)
        : base(reportService, unitOfWork, exportService, currentUserService)
    {
        _whatsAppShare = whatsAppShare;
        _featureFlags = featureFlags;
        InitReportActionServices(invoiceService);
        PageTitle = "كشف حساب عميل";
        DateFrom = null;
        DateTo = null;
    }

    public override async Task InitializeAsync()
    {
        LoadPermissions(_currentUserService, "Reports");
        Customers.Clear();
        FilteredCustomers.Clear();
        foreach (var c in (await _unitOfWork.Customers.GetAllAsync()).OrderBy(c => c.Name))
        {
            Customers.Add(c);
            FilteredCustomers.Add(c);
        }

        var pendingId = CustomerStatementNavigation.Take();
        if (pendingId is int customerId)
        {
            SelectedCustomer = Customers.FirstOrDefault(c => c.Id == customerId);
            if (SelectedCustomer is not null)
                await LoadDataAsync();
        }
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
        if (SelectedCustomer is null)
        {
            BeautifulMessageDialog.ShowWarning("يرجى اختيار عميل من القائمة");
            return;
        }

        if (DateFrom.HasValue && DateTo.HasValue && DateFrom.Value.Date > DateTo.Value.Date)
        {
            BeautifulMessageDialog.ShowWarning("تاريخ البداية يجب أن يكون قبل تاريخ النهاية");
            return;
        }

        try
        {
            IsBusy = true;
            var result = await _reportService.GetCustomerStatementAsync(SelectedCustomer.Id, DateFrom, DateTo);

            CustomerName = result.CustomerName;
            TotalDebit = FormatCurrency(result.TotalDebit);
            TotalCredit = FormatCurrency(result.TotalCredit);
            Balance = FormatCurrency(result.Balance);
            // مع MultiCurrency: عزل الرصيد بالدولار دائماً (حتى لو صفر)
            ShowBalanceUsd = _featureFlags.MultiCurrency || result.BalanceUsd != 0;
            BalanceUsd = ShowBalanceUsd ? $"$ {result.BalanceUsd:N2}" : "—";
            TransactionCount = result.TransactionCount.ToString("N0");
            PeriodLabel = BuildPeriodLabel();

            _allRows = result.Rows;
            CurrentPage = 1;
            UpdatePaginationWithFilters(_allRows, Rows);
        }
        catch (Exception ex) { BeautifulMessageDialog.ShowError(ex.Message); }
        finally { IsBusy = false; }
    }

    protected override void OnPageChanged() => UpdatePaginationWithFilters(_allRows, Rows);

    [RelayCommand]
    private void ExportToExcel()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "Excel|*.xlsx", FileName = $"كشف_حساب_{CustomerName}.xlsx" };
        if (dlg.ShowDialog() != true) return;
        var cols = new[] { "التاريخ", "البيان", "مدين", "دائن", "الرصيد" };
        var rows = _allRows.Select(r => new object[] { r.Date.ToString("yyyy/MM/dd"), r.Description, r.Debit, r.Credit, r.RunningBalance }).ToList();
        _exportService.ExportToExcel(dlg.FileName, $"كشف حساب {CustomerName}", cols, rows);
        BeautifulMessageDialog.ShowSuccess("تم التصدير بنجاح");
    }

    [RelayCommand]
    private async Task PrintAsync()
    {
        if (_allRows.Count == 0)
        {
            BeautifulMessageDialog.ShowWarning("لا توجد بيانات للطباعة");
            return;
        }

        var summary = new List<(string, string)>
        {
            ("الفترة", PeriodLabel),
            ("عدد الحركات", TransactionCount),
            ("إجمالي المدين", TotalDebit),
            ("إجمالي الدائن", TotalCredit),
            ("الرصيد د.ع", Balance)
        };
        if (ShowBalanceUsd)
            summary.Add(("الرصيد $", BalanceUsd));

        await PrintCardStyleAsync(new CardStyleReportPrintModel
        {
            Title = $"كشف حساب {CustomerName}",
            From = DateFrom,
            To = DateTo,
            PillText = PeriodLabel,
            FilterRows =
            [
                ("العميل", CustomerName),
                ("الفترة", PeriodLabel),
                ("الهاتف", SelectedCustomer?.Phone ?? "—")
            ],
            SummaryRows = summary,
            LeftPillLabel = "المدين",
            LeftPillValue = TotalDebit,
            RightPillLabel = "الرصيد",
            RightPillValue = Balance,
            TableTitle = "حركات كشف الحساب",
            Columns = ["التاريخ", "البيان", "مدين", "دائن", "الرصيد"],
            ColumnWeights = [1.2, 2.8, 1.2, 1.2, 1.3],
            NameColumnIndex = 1,
            Rows = _allRows.Select(r => new[]
            {
                r.Date.ToString("yyyy/MM/dd"), r.Description,
                MoneyCell(r.Debit), MoneyCell(r.Credit), MoneyCell(r.RunningBalance)
            }).ToList()
        });
    }

    [RelayCommand]
    private void ShareWhatsApp()
    {
        if (SelectedCustomer is null || _allRows.Count == 0)
        {
            BeautifulMessageDialog.ShowWarning("يرجى تحميل كشف الحساب أولاً");
            return;
        }

        var model = new StatementPrintModel
        {
            Title = $"كشف حساب — {CustomerName}",
            PartyName = CustomerName,
            PartyPhone = SelectedCustomer.Phone,
            FromDate = DateFrom,
            ToDate = DateTo,
            Columns = ["التاريخ", "البيان", "مدين", "دائن", "الرصيد"],
            Rows = _allRows.Select(r => new object[]
            {
                r.Date.ToString("yyyy/MM/dd"),
                r.Description,
                r.Debit,
                r.Credit,
                r.RunningBalance
            }).ToList(),
            SummaryLines =
            [
                $"الفترة: {PeriodLabel}",
                $"عدد الحركات: {TransactionCount}",
                $"إجمالي المدين: {TotalDebit}",
                $"إجمالي الدائن: {TotalCredit}",
                $"الرصيد د.ع: {Balance}",
                ..(ShowBalanceUsd ? new[] { $"الرصيد $: {BalanceUsd}" } : Array.Empty<string>())
            ]
        };

        _whatsAppShare.ShareStatement(model, SelectedCustomer.Phone, CustomerName);
    }

    [RelayCommand]
    private async Task OpenStatementDocumentFromRowAsync(object? row)
    {
        if (row is not CustomerStatementRow statementRow || statementRow.DocumentId <= 0)
            return;

        if (string.Equals(statementRow.SourceKind, "Invoice", StringComparison.OrdinalIgnoreCase))
        {
            if (InvoiceService is null)
                return;

            try
            {
                IsBusy = true;
                var invoice = await InvoiceService.GetByIdWithDetailsAsync(statementRow.DocumentId);
                if (invoice is null)
                {
                    BeautifulMessageDialog.ShowWarning("الفاتورة غير موجودة");
                    return;
                }

                InvoiceDetailDialog.Show(invoice);
            }
            catch (Exception ex)
            {
                BeautifulMessageDialog.ShowError(ex.Message);
            }
            finally
            {
                IsBusy = false;
            }

            return;
        }

        if (string.Equals(statementRow.SourceKind, "Voucher", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var voucher = await _unitOfWork.Vouchers.GetByIdAsync(statementRow.DocumentId);
                if (voucher is null)
                {
                    BeautifulMessageDialog.ShowWarning("السند غير موجود");
                    return;
                }

                BeautifulMessageDialog.ShowInfo(
                    $"سند: {voucher.VoucherNumber}\n" +
                    $"المبلغ: {voucher.Amount:N0} د.ع\n" +
                    $"التاريخ: {voucher.Date:yyyy/MM/dd}\n" +
                    (string.IsNullOrWhiteSpace(voucher.Notes) ? "" : $"ملاحظات: {voucher.Notes}"));
            }
            catch (Exception ex)
            {
                BeautifulMessageDialog.ShowError(ex.Message);
            }
        }
    }

    private string BuildPeriodLabel()
    {
        if (!DateFrom.HasValue && !DateTo.HasValue)
            return "جميع الفترات";
        if (DateFrom.HasValue && DateTo.HasValue)
            return $"{DateFrom:yyyy/MM/dd} — {DateTo:yyyy/MM/dd}";
        if (DateFrom.HasValue)
            return $"من {DateFrom:yyyy/MM/dd}";
        return $"حتى {DateTo:yyyy/MM/dd}";
    }
}
