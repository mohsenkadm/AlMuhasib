using System.Collections.ObjectModel;
using System.Windows;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Shared.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.Services;

namespace AlMuhasib.UI.ViewModels;

public partial class SupplierStatementViewModel : ReportViewModelBase
{
    private readonly IWhatsAppShareService _whatsAppShare;
    private readonly IFeatureFlagService _featureFlags;

    [ObservableProperty] private string _supplierName = "—";
    [ObservableProperty] private string _totalDebit = "0";
    [ObservableProperty] private string _totalCredit = "0";
    [ObservableProperty] private string _balance = "0";
    [ObservableProperty] private string _balanceUsd = "—";
    [ObservableProperty] private bool _showBalanceUsd;
    [ObservableProperty] private string _invoiceCount = "0";

    [ObservableProperty] private int? _selectedSupplierId;
    public ObservableCollection<Supplier> Suppliers { get; } = [];

    private List<SupplierStatementRow> _allRows = [];
    public ObservableCollection<SupplierStatementRow> Rows { get; } = [];

    public SupplierStatementViewModel(IReportService reportService, IUnitOfWork unitOfWork,
        IExportService exportService, ICurrentUserService currentUserService,
        IWhatsAppShareService whatsAppShare, IFeatureFlagService featureFlags)
        : base(reportService, unitOfWork, exportService, currentUserService)
    {
        _whatsAppShare = whatsAppShare;
        _featureFlags = featureFlags;
        PageTitle = "كشف حساب مورد";
    }

    public override async Task InitializeAsync()
    {
        LoadPermissions(_currentUserService, "Reports");
        foreach (var s in await _unitOfWork.Suppliers.GetAllAsync()) Suppliers.Add(s);
    }

    [RelayCommand]
    private async Task LoadDataAsync()
    {
        if (_selectedSupplierId is null) { BeautifulMessageDialog.ShowWarning("يرجى اختيار مورد"); return; }
        try
        {
            IsBusy = true;
            var result = await _reportService.GetSupplierStatementAsync(_selectedSupplierId.Value, DateFrom, DateTo);

            SupplierName = result.SupplierName;
            TotalDebit = FormatCurrency(result.TotalDebit);
            TotalCredit = FormatCurrency(result.TotalCredit);
            Balance = FormatCurrency(result.Balance);
            ShowBalanceUsd = _featureFlags.MultiCurrency || result.BalanceUsd != 0;
            BalanceUsd = ShowBalanceUsd ? $"$ {result.BalanceUsd:N2}" : "—";
            InvoiceCount = result.InvoiceCount.ToString("N0");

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
        var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "Excel|*.xlsx", FileName = $"كشف_حساب_{SupplierName}.xlsx" };
        if (dlg.ShowDialog() != true) return;
        var cols = new[] { "التاريخ", "البيان", "مدين", "دائن", "الرصيد" };
        var rows = _allRows.Select(r => new object[] { r.Date.ToString("yyyy/MM/dd"), r.Description, r.Debit, r.Credit, r.RunningBalance }).ToList();
        _exportService.ExportToExcel(dlg.FileName, $"كشف حساب {SupplierName}", cols, rows);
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

        var supplier = SelectedSupplierId is null
            ? null
            : Suppliers.FirstOrDefault(s => s.Id == SelectedSupplierId.Value);
        var summary = new List<(string, string)>
        {
            ("إجمالي المدين", TotalDebit),
            ("إجمالي الدائن", TotalCredit),
            ("الرصيد د.ع", Balance),
            ("عدد الفواتير", InvoiceCount)
        };
        if (ShowBalanceUsd)
            summary.Insert(3, ("الرصيد $", BalanceUsd));

        await PrintCardStyleAsync(new CardStyleReportPrintModel
        {
            Title = $"كشف حساب {SupplierName}",
            From = DateFrom,
            To = DateTo,
            PillText = "كشف حساب مورد",
            FilterRows =
            [
                ("المورد", SupplierName),
                ("الهاتف", supplier?.Phone ?? "—"),
                ("من", DateFrom?.ToString("yyyy/MM/dd") ?? "—"),
                ("إلى", DateTo?.ToString("yyyy/MM/dd") ?? "—")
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
        if (SelectedSupplierId is null || _allRows.Count == 0)
        {
            BeautifulMessageDialog.ShowWarning("يرجى تحميل كشف الحساب أولاً");
            return;
        }

        var supplier = Suppliers.FirstOrDefault(s => s.Id == SelectedSupplierId.Value);
        var model = new StatementPrintModel
        {
            Title = $"كشف حساب — {SupplierName}",
            PartyName = SupplierName,
            PartyPhone = supplier?.Phone,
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
                $"إجمالي المدين: {TotalDebit}",
                $"إجمالي الدائن: {TotalCredit}",
                $"الرصيد د.ع: {Balance}",
                ..(ShowBalanceUsd ? new[] { $"الرصيد $: {BalanceUsd}" } : Array.Empty<string>())
            ]
        };

        _whatsAppShare.ShareStatement(model, supplier?.Phone, SupplierName);
    }
}
