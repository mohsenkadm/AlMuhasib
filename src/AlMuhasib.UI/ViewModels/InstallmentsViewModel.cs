using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Threading;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Helpers;
using AlMuhasib.Core.Models;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Shared.Services;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.Models;
using AlMuhasib.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;

namespace AlMuhasib.UI.ViewModels;

public partial class InstallmentsViewModel : ViewModelBase
{
    private readonly IInstallmentService _installmentService;
    private readonly IInvoiceService _invoiceService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUserService _currentUserService;
    private readonly IExportService _exportService;
    private readonly IWhatsAppShareService _whatsAppShare;
    private readonly IFeatureFlagService _featureFlags;

    [ObservableProperty] private bool _showMultiCurrency;

    // ── Tab selection ──────────────────────────────────────
    [ObservableProperty]
    private int _selectedTabIndex;

    // ══════════════════════════════════════════════════════
    // TAB 0: ALL PLANS (كشف الأقساط العام)
    // ══════════════════════════════════════════════════════
    public ObservableCollection<InstallmentPlan> AllPlans { get; } = [];

    [ObservableProperty]
    private string _plansSearchText = string.Empty;

    [ObservableProperty]
    private InstallmentType? _selectedInstallmentTypeFilter;

    public List<InstallmentTypeFilterItem> InstallmentTypeFilters { get; } =
    [
        new(null, "الكل"),
        new(InstallmentType.Manual, "يدوي"),
        new(InstallmentType.Platform, "بيع منصة"),
        new(InstallmentType.OpeningBalance, "رصيد افتتاحي"),
    ];

    // ══════════════════════════════════════════════════════
    // TAB 1: OVERDUE (كشف المتلكئين)
    // ══════════════════════════════════════════════════════
    public ObservableCollection<Installment> OverdueInstallments { get; } = [];

    [ObservableProperty]
    private int _overdueCount;

    // ══════════════════════════════════════════════════════
    // TAB 2: PAYMENT (تسديد الأقساط)
    // ══════════════════════════════════════════════════════
    [ObservableProperty]
    private string _paymentCustomerSearch = string.Empty;

    public ObservableCollection<Customer> PaymentCustomers { get; } = [];
    public ObservableCollection<Customer> FilteredPaymentCustomers { get; } = [];

    [ObservableProperty]
    private Customer? _paymentSelectedCustomer;

    [ObservableProperty]
    private bool _isPaymentCustomerDropDownOpen;

    public ObservableCollection<InstallmentPlan> CustomerPlans { get; } = [];

    [ObservableProperty]
    private InstallmentPlan? _paymentSelectedPlan;

    public ObservableCollection<Installment> PlanInstallments { get; } = [];

    [ObservableProperty]
    private Installment? _paymentSelectedInstallment;

    [ObservableProperty]
    private decimal _paymentAmount;

    [ObservableProperty]
    private CashBox? _paymentCashBox;

    public ObservableCollection<CashBox> PaymentCashBoxes { get; } = [];
    private readonly List<CashBox> _allPaymentCashBoxes = [];

    [ObservableProperty]
    private string _paymentMessage = string.Empty;

    [ObservableProperty]
    private bool _isPaymentSuccess;

    // ── Bulk payment (جميع تبويبات التسديد) ───────────────
    public ObservableCollection<Installment> BulkSelectedInstallments { get; } = [];

    public int BulkSelectedCount => BulkSelectedInstallments.Count;

    public decimal BulkSelectedTotalRemaining =>
        BulkSelectedInstallments.Sum(i => i.RemainingAmount);

    public string BulkSelectedTotalRemainingText
    {
        get
        {
            if (BulkSelectedInstallments.Count == 0)
                return FormatAmount(0, AccountingCurrency.IQD);

            if (!ShowMultiCurrency)
                return FormatAmount(BulkSelectedTotalRemaining, AccountingCurrency.IQD);

            var currencies = BulkSelectedInstallments
                .Select(InstallmentCurrency)
                .Distinct()
                .ToList();
            if (currencies.Count > 1)
            {
                var iqd = BulkSelectedInstallments
                    .Where(i => InstallmentCurrency(i) == AccountingCurrency.IQD)
                    .Sum(i => i.RemainingAmount);
                var usd = BulkSelectedInstallments
                    .Where(i => InstallmentCurrency(i) == AccountingCurrency.USD)
                    .Sum(i => i.RemainingAmount);
                return FormatDualSummary(iqd, usd);
            }

            return FormatAmount(BulkSelectedTotalRemaining, currencies[0]);
        }
    }

    public bool HasBulkSelection => BulkSelectedCount > 0;

    [ObservableProperty]
    private string _bulkPayMessage = string.Empty;

    // ══════════════════════════════════════════════════════
    // TAB 3: DETAILED (كشف أقساط تفصيلي)
    // ══════════════════════════════════════════════════════
    [ObservableProperty]
    private string _detailedSearchText = string.Empty;

    public ObservableCollection<InstallmentPlan> DetailedPlans { get; } = [];

    [ObservableProperty]
    private InstallmentPlan? _detailedSelectedPlan;

    public ObservableCollection<Installment> DetailedInstallments { get; } = [];

    // ══════════════════════════════════════════════════════
    // TAB 4: PAID (كشف مسددة)
    // ══════════════════════════════════════════════════════
    public ObservableCollection<Installment> PaidInstallments { get; } = [];

    [ObservableProperty]
    private string _paidSearchText = string.Empty;

    public ObservableCollection<Customer> FilteredPaidCustomers { get; } = [];

    [ObservableProperty]
    private Customer? _paidSelectedCustomer;

    [ObservableProperty]
    private bool _isPaidCustomerDropDownOpen;

    // ══════════════════════════════════════════════════════
    // TAB 5: UNPAID (كشف غير مسددة)
    // ══════════════════════════════════════════════════════
    public ObservableCollection<Installment> UnpaidInstallments { get; } = [];

    [ObservableProperty]
    private string _unpaidSearchText = string.Empty;

    public ObservableCollection<Customer> FilteredUnpaidCustomers { get; } = [];

    [ObservableProperty]
    private Customer? _unpaidSelectedCustomer;

    [ObservableProperty]
    private bool _isUnpaidCustomerDropDownOpen;

    public PagerState PlansPager { get; } = new() { PageSize = 20 };
    public PagerState OverduePager { get; } = new() { PageSize = 50 };
    public PagerState PaidPager { get; } = new() { PageSize = 50 };
    public PagerState UnpaidPager { get; } = new() { PageSize = 50 };

    public InstallmentGridTotals PlansFooter { get; } = new();
    public InstallmentGridTotals OverdueFooter { get; } = new();
    public InstallmentGridTotals PaymentFooter { get; } = new();
    public InstallmentGridTotals DetailedFooter { get; } = new();
    public InstallmentGridTotals PaidFooter { get; } = new();
    public InstallmentGridTotals UnpaidFooter { get; } = new();

    // ── Shared ─────────────────────────────────────────────
    [ObservableProperty]
    private string _errorMessage = string.Empty;

    public InstallmentsViewModel(
        IInstallmentService installmentService,
        IInvoiceService invoiceService,
        IUnitOfWork unitOfWork,
        ICurrentUserService currentUserService,
        IExportService exportService,
        IWhatsAppShareService whatsAppShare,
        IFeatureFlagService featureFlags)
    {
        _installmentService = installmentService;
        _invoiceService = invoiceService;
        _unitOfWork = unitOfWork;
        _currentUserService = currentUserService;
        _exportService = exportService;
        _whatsAppShare = whatsAppShare;
        _featureFlags = featureFlags;

        PageTitle = "الأقساط";
        PlansPager.Bind(LoadAllPlansAsync);
        OverduePager.Bind(LoadOverdueAsync);
        PaidPager.Bind(LoadPaidAsync);
        UnpaidPager.Bind(LoadUnpaidAsync);
    }

    public override async Task InitializeAsync()
    {
        if (IsBusy) return;
        IsBusy = true;

        try
        {
            LoadPermissions(_currentUserService, "Installments");
            ShowMultiCurrency = _featureFlags.MultiCurrency;

            // Load CashBoxes for payment tab
            var cashBoxes = await _unitOfWork.CashBoxes.GetAllAsync();
            _allPaymentCashBoxes.Clear();
            _allPaymentCashBoxes.AddRange(cashBoxes);
            ApplyPaymentCashBoxFilter(null);

            // Load all customers for payment search
            var customers = await _unitOfWork.Customers.GetAllAsync();
            PaymentCustomers.Clear();
            FilteredPaymentCustomers.Clear();
            FilteredPaidCustomers.Clear();
            FilteredUnpaidCustomers.Clear();
            foreach (var c in customers.OrderBy(c => c.Name))
            {
                PaymentCustomers.Add(c);
                FilteredPaymentCustomers.Add(c);
                FilteredPaidCustomers.Add(c);
                FilteredUnpaidCustomers.Add(c);
            }

            // لا تحمّل كل المتأخرات هنا — تُحمَّل عند فتح التاب فقط
            await LoadAllPlansAsync();
            await RefreshSummaryAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static AccountingCurrency PlanCurrency(InstallmentPlan? plan)
        => plan?.Invoice?.Currency ?? AccountingCurrency.IQD;

    private static AccountingCurrency InstallmentCurrency(Installment? installment)
        => installment?.InstallmentPlan?.Invoice?.Currency ?? AccountingCurrency.IQD;

    private string FormatAmount(decimal amount, AccountingCurrency currency)
        => ShowMultiCurrency
            ? AccountingCurrencyHelper.Format(amount, currency)
            : AccountingCurrencyHelper.Format(amount, AccountingCurrency.IQD);

    private string FormatInstallmentAmount(Installment? installment, Func<Installment, decimal> selector)
    {
        if (installment is null) return AccountingCurrencyHelper.Format(0, AccountingCurrency.IQD);
        return FormatAmount(selector(installment), InstallmentCurrency(installment));
    }

    private string FormatDualSummary(decimal iqd, decimal usd)
    {
        if (!ShowMultiCurrency || usd == 0)
            return AccountingCurrencyHelper.Format(iqd, AccountingCurrency.IQD);
        if (iqd == 0)
            return AccountingCurrencyHelper.Format(usd, AccountingCurrency.USD);
        return $"{AccountingCurrencyHelper.Format(iqd, AccountingCurrency.IQD)} · {AccountingCurrencyHelper.Format(usd, AccountingCurrency.USD)}";
    }

    partial void OnSelectedTabIndexChanged(int value)
    {
        ClearBulkSelection();
        _ = OnTabChangedAsync(value);
    }

    public static bool CanBulkPay(Installment installment) =>
        installment.RemainingAmount > 0 && installment.Status != InstallmentStatus.Paid;

    public void SetBulkSelection(IEnumerable<Installment> installments)
    {
        var next = installments.Where(CanBulkPay).ToList();
        if (next.Count == BulkSelectedInstallments.Count
            && next.Select(i => i.Id).SequenceEqual(BulkSelectedInstallments.Select(i => i.Id)))
            return;

        BulkSelectedInstallments.Clear();
        foreach (var inst in next)
            BulkSelectedInstallments.Add(inst);
        SyncBulkCashBoxFilter();
        OnPropertyChanged(nameof(BulkSelectedCount));
        OnPropertyChanged(nameof(BulkSelectedTotalRemaining));
        OnPropertyChanged(nameof(BulkSelectedTotalRemainingText));
        OnPropertyChanged(nameof(HasBulkSelection));
    }

    [RelayCommand]
    private void ClearBulkSelection()
    {
        BulkSelectedInstallments.Clear();
        BulkPayMessage = string.Empty;
        // أعد فلتر القاصات حسب خطة التسديد إن وُجدت، وإلا اعرض الكل
        ApplyPaymentCashBoxFilter(PaymentSelectedPlan);
        OnPropertyChanged(nameof(BulkSelectedCount));
        OnPropertyChanged(nameof(BulkSelectedTotalRemaining));
        OnPropertyChanged(nameof(BulkSelectedTotalRemainingText));
        OnPropertyChanged(nameof(HasBulkSelection));
    }

    [RelayCommand]
    private async Task PaySelectedInstallmentsAsync()
    {
        BulkPayMessage = string.Empty;
        ErrorMessage = string.Empty;

        if (BulkSelectedInstallments.Count == 0)
        {
            BulkPayMessage = "يرجى اختيار قسط واحد على الأقل من الجدول (Ctrl+نقر أو السحب لتحديد عدة صفوف)";
            return;
        }

        if (PaymentCashBox is null)
        {
            BulkPayMessage = "يرجى اختيار الصندوق";
            return;
        }

        var notPayable = BulkSelectedInstallments.Where(i => !CanBulkPay(i)).ToList();
        if (notPayable.Count > 0)
        {
            BulkPayMessage = $"لا يمكن تسديد {notPayable.Count} قسط/أقساط (مسددة مسبقاً أو بدون مبلغ متبقي)";
            return;
        }

        var currencies = BulkSelectedInstallments.Select(InstallmentCurrency).Distinct().ToList();
        if (ShowMultiCurrency && currencies.Count > 1)
        {
            BulkPayMessage = "لا يمكن التسديد الجماعي لأقساط بعملات مختلفة — اختر أقساط عملة واحدة";
            return;
        }

        var batchCurrency = currencies.FirstOrDefault();
        if (ShowMultiCurrency && PaymentCashBox.Currency != batchCurrency)
        {
            BulkPayMessage = $"القاصة المحددة بعملة مختلفة عن الأقساط ({AccountingCurrencyHelper.GetLabel(batchCurrency)})";
            return;
        }

        var total = BulkSelectedTotalRemaining;
        var count = BulkSelectedCount;
        var preview = string.Join("\n", BulkSelectedInstallments.Take(8).Select(i =>
            $"• {i.InstallmentPlan?.Customer?.Name ?? "—"} — {FormatInstallmentAmount(i, x => x.RemainingAmount)} ({i.DueDate:yyyy/MM/dd})"));
        if (count > 8)
            preview += $"\n... و {count - 8} قسط/أقساط أخرى";

        var confirmed = BeautifulMessageDialog.ShowConfirm(
            $"تسديد جماعي لـ {count} قسط/أقساط\n" +
            $"الإجمالي: {FormatAmount(total, batchCurrency)}\n" +
            $"الصندوق: {PaymentCashBox.Name}\n\n" +
            preview +
            "\n\nهل تريد المتابعة؟");

        if (!confirmed) return;

        try
        {
            IsBusy = true;
            var paidSnapshot = BulkSelectedInstallments.ToList();
            var ids = paidSnapshot.Select(i => i.Id).ToList();
            var result = await _installmentService.PayInstallmentsBatchAsync(ids, PaymentCashBox.Id);

            if (result.PaidCount > 0)
            {
                await RefreshAfterBulkPayAsync();
                StageWhatsAppReceipt(BuildBulkPaymentReceipt(
                    paidSnapshot, result.TotalPaid, PaymentCashBox?.Name));
                ClearBulkSelection();

                if (result.AllSucceeded)
                {
                    BeautifulMessageDialog.ShowSuccess(
                        $"تم تسديد {result.PaidCount} قسط/أقساط بإجمالي {FormatAmount(result.TotalPaid, InstallmentCurrency(paidSnapshot.FirstOrDefault()))}\n\nيمكنك إرسال إيصال PDF عبر واتساب.");
                }
                else
                {
                    var errText = string.Join("\n", result.Errors.Take(5));
                    if (result.Errors.Count > 5)
                        errText += $"\n... و {result.Errors.Count - 5} أخطاء أخرى";
                    BeautifulMessageDialog.ShowWarning(
                        $"تم تسديد {result.PaidCount} من {ids.Count} (إجمالي {FormatAmount(result.TotalPaid, InstallmentCurrency(paidSnapshot.FirstOrDefault()))})\n\n{errText}");
                }
            }
            else
            {
                BulkPayMessage = result.Errors.Count > 0
                    ? string.Join("؛ ", result.Errors.Take(3))
                    : "لم يتم تسديد أي قسط";
            }
        }
        catch (Exception ex)
        {
            BulkPayMessage = $"خطأ: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task RefreshAfterBulkPayAsync()
    {
        InvalidateUnpaidCache();
        await RefreshSummaryAsync();
        await LoadOverdueAsync();

        switch (SelectedTabIndex)
        {
            case 2:
                await LoadPlanInstallmentsAsync(PaymentSelectedPlan);
                break;
            case 3:
                await LoadDetailedInstallmentsAsync(DetailedSelectedPlan);
                break;
            case 5:
                await LoadUnpaidAsync();
                break;
        }
    }

    private async Task OnTabChangedAsync(int tabIndex)
    {
        ErrorMessage = string.Empty;
        try
        {
            switch (tabIndex)
            {
                case 0: await LoadAllPlansAsync(); break;
                case 1: await LoadOverdueAsync(); break;
                case 4: await LoadPaidAsync(); break;
                case 5: await LoadUnpaidAsync(); break;
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = $"خطأ: {ex.Message}";
        }
    }

    // ══════════════════════════════════════════════════════
    // TAB 0: ALL PLANS
    // ══════════════════════════════════════════════════════

    [RelayCommand]
    private async Task LoadAllPlansAsync()
    {
        var (items, totalCount) = await _installmentService.GetPagedPlansAsync(
            PlansPager.CurrentPage, PlansPager.PageSize,
            string.IsNullOrWhiteSpace(PlansSearchText) ? null : PlansSearchText.Trim(),
            installmentType: SelectedInstallmentTypeFilter);

        AllPlans.Clear();
        foreach (var p in items)
            AllPlans.Add(p);

        PlansPager.ApplyStats(totalCount);
        await RefreshPlansFooterAsync();
    }

    private async Task RefreshPlansFooterAsync()
    {
        var (all, count) = await _installmentService.GetPagedPlansAsync(
            1, int.MaxValue,
            string.IsNullOrWhiteSpace(PlansSearchText) ? null : PlansSearchText.Trim(),
            installmentType: SelectedInstallmentTypeFilter);
        PlansFooter.SetFromPlans(all, $"إجمالي نتائج البحث ({count:N0} خطة)", ShowMultiCurrency);
    }

    partial void OnSelectedInstallmentTypeFilterChanged(InstallmentType? value)
    {
        PlansPager.ResetToFirstPage();
        _ = LoadAllPlansAsync();
    }

    [RelayCommand]
    private async Task PlansSearchAsync()
    {
        PlansPager.ResetToFirstPage();
        await LoadAllPlansAsync();
    }

    private static readonly string[] PlanSummaryColumns =
    [
        "العميل", "رقم الإضبارة", "العملة", "المبلغ الكلي", "عدد الأقساط", "مبلغ القسط", "تاريخ البدء",
        "رقم الفاتورة", "المسدد", "المتبقي", "أقساط مسددة"
    ];

    private static object[] BuildPlanSummaryRow(InstallmentPlan p)
    {
        var installments = p.Installments?.ToList() ?? [];
        var currency = PlanCurrency(p);
        var fmt = currency == AccountingCurrency.USD ? "N2" : "N0";
        return
        [
            p.Customer?.Name ?? "",
            p.FileNumber ?? "",
            AccountingCurrencyHelper.GetLabel(currency),
            p.TotalAmount.ToString(fmt),
            p.NumberOfInstallments,
            p.InstallmentAmount.ToString(fmt),
            p.StartDate.ToString("yyyy/MM/dd"),
            p.Invoice?.InvoiceNumber ?? "",
            installments.Sum(i => i.PaidAmount).ToString(fmt),
            installments.Sum(i => i.RemainingAmount).ToString(fmt),
            installments.Count(i => i.Status == InstallmentStatus.Paid)
        ];
    }

    private static InstallmentPlansSummaryPrintModel BuildPlansSummaryPrintModel(IEnumerable<InstallmentPlan> plans, string title)
    {
        var list = plans.ToList();
        decimal SumFor(AccountingCurrency currency, Func<InstallmentPlan, IEnumerable<Installment>, decimal> selector) =>
            list.Where(p => PlanCurrency(p) == currency)
                .Sum(p => selector(p, p.Installments ?? []));

        return new InstallmentPlansSummaryPrintModel
        {
            Title = title,
            Columns = PlanSummaryColumns,
            Rows = list.Select(BuildPlanSummaryRow).ToList(),
            PlanCount = list.Count,
            TotalAmount = SumFor(AccountingCurrency.IQD, (p, _) => p.TotalAmount),
            PaidAmount = SumFor(AccountingCurrency.IQD, (_, inst) => inst.Sum(i => i.PaidAmount)),
            RemainingAmount = SumFor(AccountingCurrency.IQD, (_, inst) => inst.Sum(i => i.RemainingAmount)),
            TotalAmountUsd = SumFor(AccountingCurrency.USD, (p, _) => p.TotalAmount),
            PaidAmountUsd = SumFor(AccountingCurrency.USD, (_, inst) => inst.Sum(i => i.PaidAmount)),
            RemainingAmountUsd = SumFor(AccountingCurrency.USD, (_, inst) => inst.Sum(i => i.RemainingAmount)),
            PaidInstallmentCount = list.SelectMany(p => p.Installments ?? []).Count(i => i.Status == InstallmentStatus.Paid)
        };
    }

    [RelayCommand]
    private void ExportPlans()
    {
        if (AllPlans.Count == 0) return;

        var dialog = new SaveFileDialog
        {
            Filter = "Excel Files|*.xlsx",
            FileName = $"كشف_الأقساط_{DateTime.Now:yyyyMMdd}.xlsx",
            DefaultExt = ".xlsx"
        };

        if (dialog.ShowDialog() != true) return;

        var rows = AllPlans.Select(BuildPlanSummaryRow).ToList();
        _exportService.ExportToExcel(dialog.FileName, "كشف الأقساط", PlanSummaryColumns, rows);
        BeautifulMessageDialog.ShowSuccess("تم التصدير بنجاح");
    }

    [RelayCommand]
    private void PrintPlans()
    {
        if (AllPlans.Count == 0) return;
        _exportService.PrintInstallmentPlansSummary(
            BuildPlansSummaryPrintModel(AllPlans, "كشف الأقساط العام"));
    }

    // ══════════════════════════════════════════════════════
    // TAB 1: OVERDUE
    // ══════════════════════════════════════════════════════

    [RelayCommand]
    private async Task LoadOverdueAsync()
    {
        try
        {
            ErrorMessage = string.Empty;
            IsBusy = true;

            var (items, totalCount) = await _installmentService.GetPagedInstallmentsAsync(
                OverduePager.CurrentPage,
                OverduePager.PageSize,
                InstallmentStatus.Overdue,
                updateOverdueStatuses: true,
                includeCashBox: false);

            OverdueInstallments.Clear();
            foreach (var i in items)
                OverdueInstallments.Add(i);

            OverduePager.ApplyStats(totalCount);
            OverdueCount = totalCount;

            var totals = await _installmentService.GetInstallmentTotalsAsync(
                InstallmentStatus.Overdue, updateOverdueStatuses: false);
            var overdueNote = ShowMultiCurrency && totals.CountUsd > 0
                ? $"إجمالي الأقساط المتأخرة — دينار + دولار منفصل"
                : "إجمالي الأقساط المتأخرة";
            OverdueFooter.SetFromTotals(totals.Count, totals.TotalAmount, totals.PaidAmount, totals.RemainingAmount,
                overdueNote, ShowMultiCurrency, totals.CountUsd, totals.TotalAmountUsd, totals.PaidAmountUsd, totals.RemainingAmountUsd);
        }
        catch (Exception ex)
        {
            ErrorMessage = $"خطأ تحميل المتأخرات: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task PrintOverdueAsync()
    {
        if (OverdueInstallments.Count == 0) return;
        await PrintCardStyleLocalAsync(new CardStyleReportPrintModel
        {
            Title = "كشف الأقساط المتأخرة",
            PillText = "أقساط متأخرة",
            FilterRows =
            [
                ("التاريخ", DateTime.Today.ToString("yyyy/MM/dd")),
                ("الحالة", "متأخر")
            ],
            SummaryRows = OverdueFooter.ToPrintSummary()
                .Select(line =>
                {
                    var parts = line.Split(':', 2);
                    return parts.Length == 2
                        ? (parts[0].Trim(), parts[1].Trim())
                        : ("ملاحظة", line);
                }).ToList(),
            LeftPillLabel = "المتبقي",
            LeftPillValue = OverdueFooter.RemainingAmountText,
            RightPillLabel = "عدد السجلات",
            RightPillValue = OverdueFooter.Count.ToString("N0"),
            TableTitle = "تفاصيل الأقساط المتأخرة",
            Columns = ["العميل", "العملة", "تاريخ الاستحقاق", "المبلغ", "المدفوع", "المتبقي"],
            ColumnWeights = [2.2, 0.9, 1.3, 1.2, 1.2, 1.2],
            Landscape = true,
            Rows = OverdueInstallments.Select(i =>
            {
                var currency = i.InstallmentPlan?.Invoice?.Currency ?? AccountingCurrency.IQD;
                var fmt = currency == AccountingCurrency.USD ? "N2" : "N0";
                return new[]
                {
                    i.InstallmentPlan?.Customer?.Name ?? "",
                    AccountingCurrencyHelper.GetLabel(currency),
                    i.DueDate.ToString("yyyy/MM/dd"),
                    i.Amount.ToString(fmt),
                    i.PaidAmount.ToString(fmt),
                    i.RemainingAmount.ToString(fmt)
                };
            }).ToList()
        });
    }

    [RelayCommand]
    private async Task PayOverdueInstallment(Installment? installment)
    {
        if (installment is null) return;
        ErrorMessage = string.Empty;

        // Show payment dialog
        var cashBoxes = PaymentCashBoxes.ToList();
        if (cashBoxes.Count == 0)
        {
            ErrorMessage = "لا توجد قاصات مسجلة";
            return;
        }

            var confirmed = BeautifulMessageDialog.ShowConfirm(
                $"هل تريد تسديد المبلغ المتبقي بالكامل؟\n" +
                $"المبلغ المتبقي: {FormatInstallmentAmount(installment, i => i.RemainingAmount)}\n" +
                $"العميل: {installment.InstallmentPlan?.Customer?.Name}");

            if (!confirmed) return;

        try
        {
            IsBusy = true;
            var cashBoxId = PaymentCashBox?.Id ?? cashBoxes[0].Id;
            var paid = installment.RemainingAmount;
            var remainingAfter = 0m;
            await _installmentService.PayInstallmentAsync(installment.Id, paid, cashBoxId);
            StageWhatsAppReceipt(BuildSinglePaymentReceipt(
                installment, paid, remainingAfter, PaymentCashBox?.Name ?? cashBoxes.First(c => c.Id == cashBoxId).Name));
            await LoadOverdueAsync();
            await RefreshSummaryAsync();
            BeautifulMessageDialog.ShowSuccess("تم التسديد بنجاح — يمكنك إرسال الإيصال عبر واتساب.");
        }
        catch (Exception ex)
        {
            ErrorMessage = $"خطأ: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    // ══════════════════════════════════════════════════════
    // TAB 2: PAYMENT SCREEN
    // ══════════════════════════════════════════════════════

    partial void OnPaymentCustomerSearchChanged(string value)
    {
        if (PaymentSelectedCustomer is not null && PaymentSelectedCustomer.Name == value)
            return;

        PaymentSelectedCustomer = null;
        CustomerComboBoxFilter.Apply(PaymentCustomers, FilteredPaymentCustomers, value);
        IsPaymentCustomerDropDownOpen = true;
    }

    partial void OnPaymentSelectedCustomerChanged(Customer? value)
    {
        if (value is not null)
        {
            PaymentCustomerSearch = value.Name;
            IsPaymentCustomerDropDownOpen = false;
        }
    }

    [RelayCommand]
    private async Task SearchCustomerPlans()
    {
        PaymentMessage = string.Empty;
        IsPaymentSuccess = false;
        CustomerPlans.Clear();
        PlanInstallments.Clear();
        PaymentSelectedPlan = null;
        PaymentSelectedInstallment = null;

        PaymentSelectedCustomer ??= ResolveCustomer(PaymentCustomerSearch, FilteredPaymentCustomers);
        if (PaymentSelectedCustomer is null)
        {
            PaymentMessage = "اكتب اسم العميل أو هاتفه ثم اختره من القائمة";
            return;
        }

        var plans = await _installmentService.GetPlansByCustomerAsync(PaymentSelectedCustomer.Id);
        foreach (var p in plans)
            CustomerPlans.Add(p);

        if (CustomerPlans.Count == 0)
            PaymentMessage = "لا توجد خطط أقساط لهذا العميل";
    }

    partial void OnPaymentSelectedPlanChanged(InstallmentPlan? value)
    {
        ClearWhatsAppReceiptOption();
        ApplyPaymentCashBoxFilter(value);
        _ = LoadPlanInstallmentsAsync(value);
    }

    private void ApplyPaymentCashBoxFilter(InstallmentPlan? plan)
    {
        if (ShowMultiCurrency && plan is not null)
            ApplyPaymentCashBoxesByCurrency(PlanCurrency(plan), filter: true);
        else
            ApplyPaymentCashBoxesByCurrency(null, filter: false);
    }

    private void ApplyPaymentCashBoxesByCurrency(AccountingCurrency? currency, bool filter)
    {
        PaymentCashBoxes.Clear();
        var filtered = ShowMultiCurrency && filter && currency.HasValue
            ? _allPaymentCashBoxes.Where(c => c.Currency == currency.Value)
            : _allPaymentCashBoxes.AsEnumerable();

        foreach (var cb in filtered)
            PaymentCashBoxes.Add(cb);

        if (PaymentCashBox is null || !PaymentCashBoxes.Contains(PaymentCashBox))
            PaymentCashBox = PaymentCashBoxes.FirstOrDefault();
    }

    /// <summary>عند التحديد الجماعي: اعرض فقط قاصات عملة الأقساط المحددة.</summary>
    private void SyncBulkCashBoxFilter()
    {
        if (!ShowMultiCurrency || BulkSelectedInstallments.Count == 0)
        {
            ApplyPaymentCashBoxFilter(PaymentSelectedPlan);
            return;
        }

        var currencies = BulkSelectedInstallments
            .Select(InstallmentCurrency)
            .Distinct()
            .ToList();

        if (currencies.Count == 1)
            ApplyPaymentCashBoxesByCurrency(currencies[0], filter: true);
        else
            ApplyPaymentCashBoxesByCurrency(null, filter: false);
    }

    private static void EnsureInstallmentPlanCurrency(IEnumerable<Installment> installments, InstallmentPlan plan)
    {
        foreach (var inst in installments)
        {
            if (inst.InstallmentPlan is null)
            {
                inst.InstallmentPlan = plan;
                continue;
            }

            if (inst.InstallmentPlan.Invoice is null && plan.Invoice is not null)
                inst.InstallmentPlan.Invoice = plan.Invoice;
            if (inst.InstallmentPlan.Customer is null && plan.Customer is not null)
                inst.InstallmentPlan.Customer = plan.Customer;
        }
    }

    private async Task LoadPlanInstallmentsAsync(InstallmentPlan? plan)
    {
        PlanInstallments.Clear();
        PaymentSelectedInstallment = null;
        PaymentAmount = 0;

        if (plan is null)
        {
            PaymentFooter.Clear();
            return;
        }

        try
        {
            var installments = (await _installmentService.GetInstallmentsByPlanIdAsync(plan.Id)).ToList();
            EnsureInstallmentPlanCurrency(installments, plan);
            PaymentFooter.SetFromInstallments(installments,
                $"خطة {plan.Invoice?.InvoiceNumber ?? plan.Id.ToString()} — {plan.Customer?.Name ?? ""}",
                ShowMultiCurrency);

            foreach (var inst in installments.Where(i => i.Status != InstallmentStatus.Paid))
                PlanInstallments.Add(inst);
        }
        catch (Exception ex)
        {
            ErrorMessage = $"خطأ: {ex.Message}";
        }
    }

    partial void OnPaymentSelectedInstallmentChanged(Installment? value)
    {
        ClearWhatsAppReceiptOption();
        if (value is not null)
            PaymentAmount = value.RemainingAmount;
        else
            PaymentAmount = 0;
    }

    [RelayCommand]
    private async Task PayInstallment()
    {
        PaymentMessage = string.Empty;
        IsPaymentSuccess = false;

        if (PaymentSelectedInstallment is null)
        {
            PaymentMessage = "يرجى اختيار القسط المراد تسديده";
            return;
        }

        if (PaymentCashBox is null)
        {
            PaymentMessage = "يرجى اختيار القاصة";
            return;
        }

        if (PaymentAmount <= 0)
        {
            PaymentMessage = "مبلغ الدفع يجب أن يكون أكبر من صفر";
            return;
        }

        if (ShowMultiCurrency && PaymentCashBox.Currency != InstallmentCurrency(PaymentSelectedInstallment))
        {
            PaymentMessage = "عملة القاصة يجب أن تطابق عملة القسط";
            return;
        }

        try
        {
            IsBusy = true;
            var inst = PaymentSelectedInstallment;
            var paid = PaymentAmount;
            var remainingAfter = inst.RemainingAmount - paid;
            await _installmentService.PayInstallmentAsync(inst.Id, paid, PaymentCashBox.Id);

            IsPaymentSuccess = true;
            PaymentMessage = $"تم تسديد {FormatAmount(paid, InstallmentCurrency(inst))} بنجاح";
            StageWhatsAppReceipt(BuildSinglePaymentReceipt(inst, paid, remainingAfter, PaymentCashBox.Name));

            await LoadPlanInstallmentsAsync(PaymentSelectedPlan);
        }
        catch (Exception ex)
        {
            PaymentMessage = $"خطأ: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    // ══════════════════════════════════════════════════════
    // TAB 3: DETAILED VIEW
    // ══════════════════════════════════════════════════════

    [RelayCommand]
    private async Task SearchDetailedPlans()
    {
        DetailedPlans.Clear();
        DetailedInstallments.Clear();
        DetailedSelectedPlan = null;

        var (items, _) = await _installmentService.GetPagedPlansAsync(
            1, 100,
            string.IsNullOrWhiteSpace(DetailedSearchText) ? null : DetailedSearchText.Trim());

        foreach (var p in items)
            DetailedPlans.Add(p);
    }

    partial void OnDetailedSelectedPlanChanged(InstallmentPlan? value)
    {
        _ = LoadDetailedInstallmentsAsync(value);
    }

    private async Task LoadDetailedInstallmentsAsync(InstallmentPlan? plan)
    {
        DetailedInstallments.Clear();
        DetailedFooter.Clear();
        if (plan is null) return;

        try
        {
            var installments = (await _installmentService.GetInstallmentsByPlanIdAsync(plan.Id)).ToList();
            EnsureInstallmentPlanCurrency(installments, plan);
            foreach (var inst in installments)
                DetailedInstallments.Add(inst);
            DetailedFooter.SetFromInstallments(installments,
                $"خطة {plan.Invoice?.InvoiceNumber ?? plan.Id.ToString()} — {plan.Customer?.Name ?? ""}",
                ShowMultiCurrency);
        }
        catch (Exception ex)
        {
            ErrorMessage = $"خطأ: {ex.Message}";
        }
    }

    // ══════════════════════════════════════════════════════
    // TAB 4: PAID
    // ══════════════════════════════════════════════════════

    partial void OnPaidSearchTextChanged(string value)
    {
        if (PaidSelectedCustomer is not null && PaidSelectedCustomer.Name == value)
            return;

        PaidSelectedCustomer = null;
        CustomerComboBoxFilter.Apply(PaymentCustomers, FilteredPaidCustomers, value);
        IsPaidCustomerDropDownOpen = true;
    }

    partial void OnPaidSelectedCustomerChanged(Customer? value)
    {
        if (value is null)
            return;

        PaidSearchText = value.Name;
        IsPaidCustomerDropDownOpen = false;
    }

    [RelayCommand]
    private async Task LoadPaidAsync()
    {
        var search = string.IsNullOrWhiteSpace(PaidSearchText) ? null : PaidSearchText.Trim();
        var (items, totalCount) = await _installmentService.GetPagedInstallmentsAsync(
            PaidPager.CurrentPage, PaidPager.PageSize, InstallmentStatus.Paid, searchTerm: search,
            updateOverdueStatuses: false);

        PaidInstallments.Clear();
        foreach (var i in items)
            PaidInstallments.Add(i);

        PaidPager.ApplyStats(totalCount);

        var totals = await _installmentService.GetInstallmentTotalsAsync(
            InstallmentStatus.Paid, searchTerm: search, updateOverdueStatuses: false);
        var paidNote = ShowMultiCurrency && totals.CountUsd > 0
            ? $"إجمالي الأقساط المسددة — دينار + دولار منفصل"
            : $"إجمالي الأقساط المسددة ({totals.Count:N0})";
        PaidFooter.SetFromTotals(totals.Count, totals.TotalAmount, totals.PaidAmount, totals.RemainingAmount, paidNote,
            ShowMultiCurrency, totals.CountUsd, totals.TotalAmountUsd, totals.PaidAmountUsd, totals.RemainingAmountUsd);
    }

    [RelayCommand]
    private async Task PaidSearchAsync()
    {
        PaidSelectedCustomer ??= ResolveCustomer(PaidSearchText, FilteredPaidCustomers);
        PaidPager.ResetToFirstPage();
        await LoadPaidAsync();
    }

    [RelayCommand]
    private void ExportPaid()
    {
        if (PaidInstallments.Count == 0) return;
        var dialog = new SaveFileDialog
        {
            Filter = "Excel Files|*.xlsx",
            FileName = $"أقساط_مسددة_{DateTime.Now:yyyyMMdd}.xlsx",
            DefaultExt = ".xlsx"
        };
        if (dialog.ShowDialog() != true) return;

        var columns = new[] { "العميل", "تاريخ الاستحقاق", "المبلغ", "المسدد", "تاريخ التسديد", "القاصة" };
        var rows = PaidInstallments.Select(i => new object[]
        {
            i.InstallmentPlan?.Customer?.Name ?? "",
            i.DueDate.ToString("yyyy/MM/dd"),
            i.Amount,
            i.PaidAmount,
            i.PaymentDate?.ToString("yyyy/MM/dd") ?? "",
            i.CashBox?.Name ?? ""
        }).ToList();

        _exportService.ExportToExcel(dialog.FileName, "أقساط مسددة", columns, rows);
        BeautifulMessageDialog.ShowSuccess("تم التصدير بنجاح");
    }

    [RelayCommand]
    private async Task PrintPaidAsync()
    {
        if (PaidInstallments.Count == 0) return;
        await PrintCardStyleLocalAsync(new CardStyleReportPrintModel
        {
            Title = "كشف الأقساط المسددة",
            PillText = "أقساط مسددة",
            FilterRows =
            [
                ("التاريخ", DateTime.Today.ToString("yyyy/MM/dd")),
                ("الحالة", "مسدد")
            ],
            SummaryRows = PaidFooter.ToPrintSummary()
                .Select(line =>
                {
                    var parts = line.Split(':', 2);
                    return parts.Length == 2
                        ? (parts[0].Trim(), parts[1].Trim())
                        : ("ملاحظة", line);
                }).ToList(),
            LeftPillLabel = "المسدد",
            LeftPillValue = PaidFooter.PaidAmountText,
            RightPillLabel = "عدد السجلات",
            RightPillValue = PaidFooter.Count.ToString("N0"),
            TableTitle = "تفاصيل الأقساط المسددة",
            Columns = ["العميل", "تاريخ الاستحقاق", "المبلغ", "المسدد", "تاريخ التسديد"],
            ColumnWeights = [2.4, 1.4, 1.3, 1.3, 1.4],
            Landscape = true,
            Rows = PaidInstallments.Select(i => new[]
            {
                i.InstallmentPlan?.Customer?.Name ?? "",
                i.DueDate.ToString("yyyy/MM/dd"),
                i.Amount.ToString("N0"),
                i.PaidAmount.ToString("N0"),
                i.PaymentDate?.ToString("yyyy/MM/dd") ?? ""
            }).ToList()
        });
    }

    // ══════════════════════════════════════════════════════
    // TAB 5: UNPAID
    // ══════════════════════════════════════════════════════

    partial void OnUnpaidSearchTextChanged(string value)
    {
        if (UnpaidSelectedCustomer is not null && UnpaidSelectedCustomer.Name == value)
            return;

        UnpaidSelectedCustomer = null;
        CustomerComboBoxFilter.Apply(PaymentCustomers, FilteredUnpaidCustomers, value);
        IsUnpaidCustomerDropDownOpen = true;
    }

    partial void OnUnpaidSelectedCustomerChanged(Customer? value)
    {
        if (value is null)
            return;

        UnpaidSearchText = value.Name;
        IsUnpaidCustomerDropDownOpen = false;
    }

    private static readonly InstallmentStatus[] UnpaidStatuses =
    [
        InstallmentStatus.Pending,
        InstallmentStatus.Overdue,
        InstallmentStatus.PartiallyPaid
    ];

    private bool _unpaidOverdueSynced;
    private string? _unpaidTotalsCacheKey;
    private (int Count, decimal TotalAmount, decimal PaidAmount, decimal RemainingAmount,
        int CountUsd, decimal TotalAmountUsd, decimal PaidAmountUsd, decimal RemainingAmountUsd)? _unpaidTotalsCache;

    [RelayCommand]
    private async Task LoadUnpaidAsync()
    {
        var search = string.IsNullOrWhiteSpace(UnpaidSearchText) ? null : UnpaidSearchText.Trim();

        try
        {
            ErrorMessage = string.Empty;
            IsBusy = true;

            // عرض الصفحة أولاً دون انتظار تحديث المتأخر/الإجماليات الثقيلة
            var (items, totalCount) = await _installmentService.GetPagedInstallmentsAsync(
                UnpaidPager.CurrentPage,
                UnpaidPager.PageSize,
                searchTerm: search,
                statuses: UnpaidStatuses,
                updateOverdueStatuses: false,
                includeCashBox: false);

            UnpaidInstallments.Clear();
            foreach (var i in items)
                UnpaidInstallments.Add(i);

            UnpaidPager.ApplyStats(totalCount);
            IsBusy = false;

            // تحديث حالة المتأخر في الخلفية مرة واحدة
            if (!_unpaidOverdueSynced)
            {
                _ = SyncUnpaidOverdueInBackgroundAsync(search);
            }
            else
            {
                await EnsureUnpaidTotalsAsync(search);
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = $"خطأ تحميل غير المسددات: {ex.Message}";
            IsBusy = false;
        }
    }

    private static Customer? ResolveCustomer(
        string? searchText,
        IReadOnlyCollection<Customer> filteredCustomers)
    {
        var term = searchText?.Trim();
        if (string.IsNullOrWhiteSpace(term))
            return null;

        var exact = filteredCustomers.FirstOrDefault(customer =>
            string.Equals(customer.Name, term, StringComparison.OrdinalIgnoreCase)
            || string.Equals(customer.Phone, term, StringComparison.OrdinalIgnoreCase)
            || string.Equals(customer.FileNumber, term, StringComparison.OrdinalIgnoreCase));

        return exact ?? (filteredCustomers.Count == 1 ? filteredCustomers.First() : null);
    }

    private async Task SyncUnpaidOverdueInBackgroundAsync(string? search)
    {
        try
        {
            await _installmentService.UpdateOverdueStatusesAsync();
            _unpaidOverdueSynced = true;
            _unpaidTotalsCache = null;

            // إعادة تحميل الصفحة الحالية بعد تحديث الحالات (بدون Busy كامل)
            var (items, totalCount) = await _installmentService.GetPagedInstallmentsAsync(
                UnpaidPager.CurrentPage,
                UnpaidPager.PageSize,
                searchTerm: search,
                statuses: UnpaidStatuses,
                updateOverdueStatuses: false,
                includeCashBox: false);

            UnpaidInstallments.Clear();
            foreach (var i in items)
                UnpaidInstallments.Add(i);
            UnpaidPager.ApplyStats(totalCount);

            await EnsureUnpaidTotalsAsync(search);
        }
        catch (Exception ex)
        {
            ErrorMessage = $"تعذر تحديث حالات التأخير: {ex.Message}";
        }
    }

    private async Task EnsureUnpaidTotalsAsync(string? search)
    {
        var totalsKey = search ?? string.Empty;
        if (_unpaidTotalsCache is null || !string.Equals(_unpaidTotalsCacheKey, totalsKey, StringComparison.Ordinal))
        {
            var totals = await _installmentService.GetInstallmentTotalsAsync(
                searchTerm: search, statuses: UnpaidStatuses, updateOverdueStatuses: false);
            _unpaidTotalsCache = totals;
            _unpaidTotalsCacheKey = totalsKey;
        }

        var cached = _unpaidTotalsCache.Value;
        var unpaidNote = ShowMultiCurrency && cached.CountUsd > 0
            ? $"إجمالي غير المسدد — دينار + دولار منفصل"
            : $"إجمالي الأقساط غير المسددة ({cached.Count:N0})";
        UnpaidFooter.SetFromTotals(cached.Count, cached.TotalAmount, cached.PaidAmount, cached.RemainingAmount, unpaidNote,
            ShowMultiCurrency, cached.CountUsd, cached.TotalAmountUsd, cached.PaidAmountUsd, cached.RemainingAmountUsd);
    }

    [RelayCommand]
    private async Task UnpaidSearchAsync()
    {
        UnpaidSelectedCustomer ??= ResolveCustomer(UnpaidSearchText, FilteredUnpaidCustomers);
        _unpaidTotalsCache = null;
        UnpaidPager.ResetToFirstPage();
        await LoadUnpaidAsync();
    }

    private void InvalidateUnpaidCache()
    {
        _unpaidOverdueSynced = false;
        _unpaidTotalsCache = null;
    }

    [RelayCommand]
    private void ExportUnpaid()
    {
        if (UnpaidInstallments.Count == 0) return;
        var dialog = new SaveFileDialog
        {
            Filter = "Excel Files|*.xlsx",
            FileName = $"أقساط_غير_مسددة_{DateTime.Now:yyyyMMdd}.xlsx",
            DefaultExt = ".xlsx"
        };
        if (dialog.ShowDialog() != true) return;

        var columns = new[] { "العميل", "الحالة", "تاريخ الاستحقاق", "المبلغ", "المسدد", "المتبقي" };
        var rows = UnpaidInstallments.Select(i => new object[]
        {
            i.InstallmentPlan?.Customer?.Name ?? "",
            StatusToArabic(i.Status),
            i.DueDate.ToString("yyyy/MM/dd"),
            i.Amount,
            i.PaidAmount,
            i.RemainingAmount
        }).ToList();

        _exportService.ExportToExcel(dialog.FileName, "أقساط غير مسددة", columns, rows);
        BeautifulMessageDialog.ShowSuccess("تم التصدير بنجاح");
    }

    [RelayCommand]
    private async Task PrintUnpaidAsync()
    {
        if (UnpaidInstallments.Count == 0) return;
        await PrintCardStyleLocalAsync(new CardStyleReportPrintModel
        {
            Title = "كشف الأقساط غير المسددة",
            PillText = "أقساط غير مسددة",
            FilterRows =
            [
                ("التاريخ", DateTime.Today.ToString("yyyy/MM/dd")),
                ("الحالة", "غير مسدد")
            ],
            SummaryRows = UnpaidFooter.ToPrintSummary()
                .Select(line =>
                {
                    var parts = line.Split(':', 2);
                    return parts.Length == 2
                        ? (parts[0].Trim(), parts[1].Trim())
                        : ("ملاحظة", line);
                }).ToList(),
            LeftPillLabel = "المتبقي",
            LeftPillValue = UnpaidFooter.RemainingAmountText,
            RightPillLabel = "عدد السجلات",
            RightPillValue = UnpaidFooter.Count.ToString("N0"),
            TableTitle = "تفاصيل الأقساط غير المسددة",
            Columns = ["العميل", "الحالة", "تاريخ الاستحقاق", "المبلغ", "المتبقي"],
            ColumnWeights = [2.4, 1.2, 1.4, 1.3, 1.3],
            Landscape = true,
            Rows = UnpaidInstallments.Select(i => new[]
            {
                i.InstallmentPlan?.Customer?.Name ?? "",
                StatusToArabic(i.Status),
                i.DueDate.ToString("yyyy/MM/dd"),
                i.Amount.ToString("N0"),
                i.RemainingAmount.ToString("N0")
            }).ToList()
        });
    }

    private async Task PrintCardStyleLocalAsync(CardStyleReportPrintModel model)
    {
        try
        {
            IsBusy = true;
            await Dispatcher.Yield(DispatcherPriority.Render);
            var document = CardStyleReportDocumentBuilder.Build(model);
            IsBusy = false;
            DocumentPrintHelper.PrintWithPreview(
                document,
                model.Title,
                InvoicePaperSizes.GetPageSize(
                    model.Landscape ? InvoicePaperSizes.A4Landscape : InvoicePaperSizes.A4));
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

    [RelayCommand]
    private async Task PrintDetailedAsync()
    {
        if (DetailedSelectedPlan is null || DetailedInstallments.Count == 0) return;

        var model = BuildPlanDetailPrintModel(DetailedSelectedPlan, DetailedInstallments);
        _exportService.PrintInstallmentPlanDetail(model);
        await Task.CompletedTask;
    }

    [RelayCommand]
    private async Task PrintAllDetailedPlansAsync()
    {
        if (DetailedPlans.Count == 0)
        {
            BeautifulMessageDialog.ShowWarning("لا توجد خطط للطباعة — ابحث عن عميل أولاً");
            return;
        }

        try
        {
            IsBusy = true;
            var sections = new List<InstallmentPlanDetailPrintModel>();
            foreach (var plan in DetailedPlans)
            {
                var installments = await _installmentService.GetInstallmentsByPlanIdAsync(plan.Id);
                sections.Add(BuildPlanDetailPrintModel(plan, installments));
            }

            var customerName = DetailedPlans.FirstOrDefault()?.Customer?.Name ?? "العميل";
            _exportService.PrintInstallmentMultiPlanDetail(sections,
                $"كشف أقساط تفصيلي — {customerName}");
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError($"تعذر الطباعة:\n{ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static string StatusToArabic(InstallmentStatus status) => status switch
    {
        InstallmentStatus.Paid => "مسدد",
        InstallmentStatus.PartiallyPaid => "مسدد جزئياً",
        InstallmentStatus.Overdue => "متأخر",
        InstallmentStatus.Pending => "قيد الانتظار",
        _ => status.ToString()
    };

    // ══════════════════════════════════════════════════════
    // INLINE ACTIONS: PAY & CANCEL PAYMENT
    // ══════════════════════════════════════════════════════

    [RelayCommand]
    private async Task PayUnpaidInstallment(Installment? installment)
    {
        if (installment is null) return;
        ErrorMessage = string.Empty;

        var cashBoxes = PaymentCashBoxes.ToList();
        if (cashBoxes.Count == 0)
        {
            ErrorMessage = "لا توجد قاصات مسجلة";
            return;
        }

        var confirmed = BeautifulMessageDialog.ShowConfirm(
            $"هل تريد تسديد المبلغ المتبقي بالكامل؟\n" +
                $"المبلغ المتبقي: {FormatInstallmentAmount(installment, i => i.RemainingAmount)}\n" +
            $"العميل: {installment.InstallmentPlan?.Customer?.Name}");

        if (!confirmed) return;

        try
        {
            IsBusy = true;
            var cashBoxId = PaymentCashBox?.Id ?? cashBoxes[0].Id;
            var paid = installment.RemainingAmount;
            await _installmentService.PayInstallmentAsync(installment.Id, paid, cashBoxId);
            StageWhatsAppReceipt(BuildSinglePaymentReceipt(
                installment, paid, 0, PaymentCashBox?.Name ?? cashBoxes.First(c => c.Id == cashBoxId).Name));
            InvalidateUnpaidCache();
            await LoadUnpaidAsync();
            await RefreshSummaryAsync();
            BeautifulMessageDialog.ShowSuccess("تم التسديد بنجاح — يمكنك إرسال الإيصال عبر واتساب.");
        }
        catch (Exception ex)
        {
            ErrorMessage = $"خطأ: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task CancelPaidInstallment(Installment? installment)
    {
        if (installment is null) return;
        ErrorMessage = string.Empty;

        var confirmed = BeautifulMessageDialog.ShowConfirm(
            $"هل تريد إلغاء تسديد هذا القسط؟\n" +
            $"المبلغ المدفوع: {FormatInstallmentAmount(installment, i => i.PaidAmount)}\n" +
            $"العميل: {installment.InstallmentPlan?.Customer?.Name}\n\n" +
            $"⚠ سيتم خصم المبلغ من رصيد القاصة");

        if (!confirmed) return;

        try
        {
            IsBusy = true;
            await _installmentService.CancelPaymentAsync(installment.Id);
            await LoadPaidAsync();
            await RefreshSummaryAsync();
            BeautifulMessageDialog.ShowSuccess("تم إلغاء التسديد بنجاح");
        }
        catch (Exception ex)
        {
            ErrorMessage = $"خطأ: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task PayDetailedInstallment(Installment? installment)
    {
        if (installment is null || installment.Status == InstallmentStatus.Paid) return;
        ErrorMessage = string.Empty;

        var cashBoxes = PaymentCashBoxes.ToList();
        if (cashBoxes.Count == 0)
        {
            ErrorMessage = "لا توجد قاصات مسجلة";
            return;
        }

        var confirmed = BeautifulMessageDialog.ShowConfirm(
            $"هل تريد تسديد المبلغ المتبقي بالكامل؟\n" +
            $"المبلغ المتبقي: {FormatInstallmentAmount(installment, i => i.RemainingAmount)}");

        if (!confirmed) return;

        try
        {
            IsBusy = true;
            var cashBoxId = PaymentCashBox?.Id ?? cashBoxes[0].Id;
            var paid = installment.RemainingAmount;
            await _installmentService.PayInstallmentAsync(installment.Id, paid, cashBoxId);
            StageWhatsAppReceipt(BuildSinglePaymentReceipt(
                installment, paid, 0, PaymentCashBox?.Name ?? cashBoxes.First(c => c.Id == cashBoxId).Name));
            await LoadDetailedInstallmentsAsync(DetailedSelectedPlan);
            await RefreshSummaryAsync();
            BeautifulMessageDialog.ShowSuccess("تم التسديد بنجاح — يمكنك إرسال الإيصال عبر واتساب.");
        }
        catch (Exception ex)
        {
            ErrorMessage = $"خطأ: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task CancelDetailedInstallment(Installment? installment)
    {
        if (installment is null || installment.PaidAmount <= 0) return;
        ErrorMessage = string.Empty;

        var confirmed = BeautifulMessageDialog.ShowConfirm(
            $"هل تريد إلغاء تسديد هذا القسط؟\n" +
            $"المبلغ المدفوع: {FormatInstallmentAmount(installment, i => i.PaidAmount)}\n\n" +
            $"⚠ سيتم خصم المبلغ من رصيد القاصة");

        if (!confirmed) return;

        try
        {
            IsBusy = true;
            await _installmentService.CancelPaymentAsync(installment.Id);
            await LoadDetailedInstallmentsAsync(DetailedSelectedPlan);
            await RefreshSummaryAsync();
            BeautifulMessageDialog.ShowSuccess("تم إلغاء التسديد بنجاح");
        }
        catch (Exception ex)
        {
            ErrorMessage = $"خطأ: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    // ══════════════════════════════════════════════════════
    // SUMMARY
    // ══════════════════════════════════════════════════════

    [ObservableProperty]
    private int _summaryTotalPlans;

    [ObservableProperty]
    private decimal _summaryTotalAmount;

    [ObservableProperty]
    private decimal _summaryPaidAmount;

    [ObservableProperty]
    private decimal _summaryRemainingAmount;

    [ObservableProperty]
    private string _summaryTotalAmountText = "0 د.ع";

    [ObservableProperty]
    private string _summaryPaidAmountText = "0 د.ع";

    [ObservableProperty]
    private string _summaryRemainingAmountText = "0 د.ع";

    [ObservableProperty]
    private int _summaryPaidCount;

    [ObservableProperty]
    private int _summaryUnpaidCount;

    [ObservableProperty]
    private int _summaryOverdueCount;

    private async Task RefreshSummaryAsync()
    {
        try
        {
            var (_, planCount) = await _installmentService.GetPagedPlansAsync(1, 1);
            var paid = await _installmentService.GetInstallmentTotalsAsync(InstallmentStatus.Paid);
            var overdue = await _installmentService.GetInstallmentTotalsAsync(InstallmentStatus.Overdue);
            var unpaid = await _installmentService.GetInstallmentTotalsAsync(statuses: UnpaidStatuses);
            var pendingPartial = await _installmentService.GetInstallmentTotalsAsync(
                statuses: [InstallmentStatus.Pending, InstallmentStatus.PartiallyPaid]);

            SummaryTotalPlans = planCount;
            SummaryPaidCount = ShowMultiCurrency ? paid.Count + paid.CountUsd : paid.Count;
            SummaryUnpaidCount = ShowMultiCurrency
                ? pendingPartial.Count + pendingPartial.CountUsd
                : pendingPartial.Count;
            SummaryOverdueCount = ShowMultiCurrency ? overdue.Count + overdue.CountUsd : overdue.Count;
            OverdueCount = SummaryOverdueCount;
            SummaryPaidAmount = paid.PaidAmount;
            SummaryRemainingAmount = unpaid.RemainingAmount;
            SummaryTotalAmount = paid.TotalAmount + unpaid.TotalAmount;

            SummaryPaidAmountText = FormatDualSummary(
                paid.PaidAmount,
                ShowMultiCurrency ? paid.PaidAmountUsd : 0);
            SummaryRemainingAmountText = FormatDualSummary(
                unpaid.RemainingAmount,
                ShowMultiCurrency ? unpaid.RemainingAmountUsd : 0);
            SummaryTotalAmountText = FormatDualSummary(
                paid.TotalAmount + unpaid.TotalAmount,
                ShowMultiCurrency ? paid.TotalAmountUsd + unpaid.TotalAmountUsd : 0);
        }
        catch
        {
            // Silently ignore summary errors
        }
    }
}

public record InstallmentTypeFilterItem(InstallmentType? Value, string Label)
{
    public override string ToString() => Label;
}
