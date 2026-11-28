using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Threading;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Shared.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.Services;

namespace AlMuhasib.UI.ViewModels;

public partial class InvestorsViewModel : ViewModelBase, IInvestorLookupHost
{
    private readonly IInvestorService _investorService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IExportService _exportService;
    private readonly IWhatsAppShareService _whatsAppShare;
    private readonly ICurrentUserService _currentUserService;
    private readonly IInvestorRefreshService _investorRefresh;
    private readonly IUserPreferencesService _userPreferences;
    private readonly IFeatureFlagService _featureFlags;

    public InvestorsViewModel(IInvestorService investorService, IUnitOfWork unitOfWork, IExportService exportService,
        IWhatsAppShareService whatsAppShare,
        ICurrentUserService currentUserService, IInvestorRefreshService investorRefresh,
        IUserPreferencesService userPreferences,
        ICustomFieldSettingsService customFieldSettings,
        IFeatureFlagService featureFlags)
    {
        _investorService = investorService;
        _unitOfWork = unitOfWork;
        _exportService = exportService;
        _whatsAppShare = whatsAppShare;
        _currentUserService = currentUserService;
        _investorRefresh = investorRefresh;
        _userPreferences = userPreferences;
        _featureFlags = featureFlags;
        IsCardView = ListViewModeHelper.LoadIsCardView(_userPreferences, ListViewModeKeys.Investors);
        PageTitle = "المستثمرون";
        ConfigureCustomFields(customFieldSettings);
    }

    [ObservableProperty]
    private int _selectedTabIndex;

    // ══════════════════════════════════════════════════════
    // TAB 0: INVESTOR LIST (قائمة المستثمرين)
    // ══════════════════════════════════════════════════════

    public ObservableCollection<InvestorRow> Investors { get; } = [];

    [ObservableProperty]
    private InvestorRow? _selectedInvestor;

    [ObservableProperty]
    private bool _isCardView;

    // Add/Edit form
    [ObservableProperty]
    private string _formName = string.Empty;

    [ObservableProperty]
    private string _formPhone = string.Empty;

    [ObservableProperty]
    private decimal _formProfitPercentage;

    [ObservableProperty]
    private bool _isEditing;

    private int _editingInvestorId;

    [RelayCommand]
    private async Task SaveInvestorAsync()
    {
        if (string.IsNullOrWhiteSpace(FormName))
        {
            BeautifulMessageDialog.ShowWarning("أدخل اسم المستثمر");
            return;
        }
        if (FormProfitPercentage < 0 || FormProfitPercentage > 100)
        {
            BeautifulMessageDialog.ShowWarning("نسبة الربح يجب أن تكون بين 0 و 100");
            return;
        }

        try
        {
            IsBusy = true;
            int? focusId;
            if (IsEditing)
            {
                await _investorService.UpdateInvestorAsync(_editingInvestorId, FormName.Trim(),
                    string.IsNullOrWhiteSpace(FormPhone) ? null : FormPhone.Trim(), FormProfitPercentage,
                    SerializeCustomFieldsFromEditors());
                focusId = _editingInvestorId;
            }
            else
            {
                var created = await _investorService.AddInvestorAsync(FormName.Trim(),
                    string.IsNullOrWhiteSpace(FormPhone) ? null : FormPhone.Trim(), FormProfitPercentage,
                    SerializeCustomFieldsFromEditors());
                focusId = created.Id;
            }
            ResetForm();
            await ResetCustomFieldEditorsAsync(null);
            await RefreshInvestorsAsync();
            _investorRefresh.NotifyChanged();
            SelectInvestorInLists(focusId);
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task EditInvestor(InvestorRow? row)
    {
        if (row is not null)
            SelectedInvestor = row;
        if (SelectedInvestor is null) return;
        if (!CanEdit)
        {
            BeautifulMessageDialog.ShowWarning("ليس لديك صلاحية تعديل المستثمرين");
            return;
        }
        FormName = SelectedInvestor.Name;
        FormPhone = SelectedInvestor.Phone ?? string.Empty;
        FormProfitPercentage = SelectedInvestor.ProfitPercentage;
        _editingInvestorId = SelectedInvestor.Id;
        IsEditing = true;
        await ResetCustomFieldEditorsAsync(SelectedInvestor.CustomFieldsJson);
    }

    [RelayCommand]
    private async Task DeleteInvestorAsync(InvestorRow? row)
    {
        if (row is not null)
            SelectedInvestor = row;
        if (SelectedInvestor is null) return;
        if (!CanDelete)
        {
            BeautifulMessageDialog.ShowWarning("ليس لديك صلاحية حذف المستثمرين");
            return;
        }

        if (SelectedInvestor.TotalDeposit != 0)
        {
            BeautifulMessageDialog.ShowWarning(
                $"لا يمكن حذف «{SelectedInvestor.Name}» لأن له رصيد إيداع متبقٍ ({SelectedInvestor.TotalDeposit:N0}).\nاسحب الرصيد أولاً من تبويب السحب.");
            return;
        }

        var confirmed = BeautifulMessageDialog.ShowConfirm(
            $"حذف المستثمر «{SelectedInvestor.Name}»؟\nسيُخفى من القوائم مع الإبقاء على السجلات التاريخية (توزيعات/حركات).");
        if (!confirmed) return;

        try
        {
            IsBusy = true;
            await _investorService.DeleteInvestorAsync(SelectedInvestor.Id);
            ResetForm();
            await ResetCustomFieldEditorsAsync(null);
            await RefreshAllAsync();
            _investorRefresh.NotifyChanged();
            BeautifulMessageDialog.ShowSuccess("تم حذف المستثمر");
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
        finally { IsBusy = false; }
    }

    partial void OnIsCardViewChanged(bool value) =>
        ListViewModeHelper.SaveIsCardView(_userPreferences, ListViewModeKeys.Investors, value);

    [RelayCommand]
    private async Task CancelEdit()
    {
        ResetForm();
        await ResetCustomFieldEditorsAsync(null);
    }

    private void ResetForm()
    {
        FormName = string.Empty;
        FormPhone = string.Empty;
        FormProfitPercentage = 0;
        IsEditing = false;
        _editingInvestorId = 0;
    }

    [RelayCommand]
    private void ExportInvestors()
    {
        var columns = new[] { "الاسم", "الهاتف", "إجمالي الإيداع", "نسبة الربح %", "إجمالي الأرباح" };
        var rows = Investors.Select(i => new object[]
        {
            i.Name, i.Phone ?? "", i.TotalDeposit.ToString("N0"),
            i.ProfitPercentage.ToString("N2"), i.TotalProfitsEarned.ToString("N0")
        }).ToList();

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "Excel Files|*.xlsx",
            FileName = $"المستثمرون_{DateTime.Now:yyyyMMdd}.xlsx"
        };
        if (dialog.ShowDialog() == true)
        {
            _exportService.ExportToExcel(dialog.FileName, "المستثمرون", columns, (IList<object[]>)rows);
            BeautifulMessageDialog.ShowSuccess("تم التصدير بنجاح");
        }
    }

    [RelayCommand]
    private async Task PrintTableAsync()
    {
        try
        {
            IsBusy = true;
            await Dispatcher.Yield(DispatcherPriority.Render);
            var document = InvestorsDocumentBuilder.BuildInvestorsList(new InvestorsListPrintModel
            {
                Rows = Investors.Select(i => new InvestorListPrintRow
                {
                    Name = i.Name,
                    Phone = i.Phone,
                    TotalDeposit = i.TotalDeposit,
                    ProfitPercentage = i.ProfitPercentage,
                    TotalProfitsEarned = i.TotalProfitsEarned
                }).ToList()
            });
            IsBusy = false;
            DocumentPrintHelper.PrintWithPreview(
                document,
                "قائمة المستثمرين",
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

    // ══════════════════════════════════════════════════════
    // TAB 1: DEPOSIT (سند إيداع مستثمر)
    // ══════════════════════════════════════════════════════

    public ObservableCollection<CashBox> CashBoxes { get; } = [];
    public ObservableCollection<Investor> InvestorsList { get; } = [];

    [ObservableProperty]
    private Investor? _depositInvestor;

    [ObservableProperty]
    private decimal _depositAmount;

    [ObservableProperty]
    private DateTime _depositDate = DateTime.Now;

    [ObservableProperty]
    private CashBox? _depositCashBox;

    [ObservableProperty]
    private string _depositNotes = string.Empty;

    public ObservableCollection<InvestorTransaction> RecentDeposits { get; } = [];

    [RelayCommand]
    private async Task SubmitDepositAsync()
    {
        if (DepositInvestor is null)
        {
            BeautifulMessageDialog.ShowWarning("اختر المستثمر");
            return;
        }
        if (DepositAmount <= 0)
        {
            BeautifulMessageDialog.ShowWarning("أدخل مبلغ صحيح");
            return;
        }
        if (DepositCashBox is null)
        {
            BeautifulMessageDialog.ShowWarning("اختر القاصة");
            return;
        }

        try
        {
            IsBusy = true;
            var investor = DepositInvestor;
            var amount = DepositAmount;
            var date = DepositDate;
            var cashBoxName = DepositCashBox.Name;
            var notes = string.IsNullOrWhiteSpace(DepositNotes) ? null : DepositNotes.Trim();

            await _investorService.DepositAsync(
                investor.Id, amount, date, DepositCashBox.Id, notes);

            StageWhatsAppReceipt(BuildDepositPrintModel(investor, amount, date, cashBoxName, notes));

            BeautifulMessageDialog.ShowSuccess("تم تسجيل الإيداع بنجاح");
            DepositAmount = 0;
            DepositNotes = string.Empty;
            DepositDate = DateTime.Now;

            await LoadRecentDepositsAsync();
            await RefreshInvestorsAsync();
            await LoadCashBoxesAsync();
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
        finally { IsBusy = false; }
    }

    // ══════════════════════════════════════════════════════
    // TAB 2: WITHDRAWAL (سند سحب من إيداع)
    // ══════════════════════════════════════════════════════

    [ObservableProperty]
    private Investor? _withdrawInvestor;

    [ObservableProperty]
    private decimal _withdrawAmount;

    [ObservableProperty]
    private DateTime _withdrawDate = DateTime.Now;

    [ObservableProperty]
    private CashBox? _withdrawCashBox;

    [ObservableProperty]
    private string _withdrawNotes = string.Empty;

    [ObservableProperty]
    private string _withdrawMaxInfo = string.Empty;

    public ObservableCollection<InvestorTransaction> RecentWithdrawals { get; } = [];

    partial void OnWithdrawInvestorChanged(Investor? value)
    {
        WithdrawMaxInfo = value is not null
            ? $"الحد الأقصى للسحب: {value.TotalDeposit:N0}"
            : string.Empty;
    }

    [RelayCommand]
    private async Task SubmitWithdrawalAsync()
    {
        if (WithdrawInvestor is null)
        {
            BeautifulMessageDialog.ShowWarning("اختر المستثمر");
            return;
        }
        if (WithdrawAmount <= 0)
        {
            BeautifulMessageDialog.ShowWarning("أدخل مبلغ صحيح");
            return;
        }
        if (WithdrawCashBox is null)
        {
            BeautifulMessageDialog.ShowWarning("اختر القاصة");
            return;
        }

        try
        {
            IsBusy = true;
            var investor = WithdrawInvestor;
            var amount = WithdrawAmount;
            var date = WithdrawDate;
            var cashBoxName = WithdrawCashBox.Name;
            var notes = string.IsNullOrWhiteSpace(WithdrawNotes) ? null : WithdrawNotes.Trim();

            await _investorService.WithdrawAsync(
                investor.Id, amount, date, WithdrawCashBox.Id, notes);

            StageWhatsAppReceipt(BuildWithdrawalPrintModel(investor, amount, date, cashBoxName, notes));

            BeautifulMessageDialog.ShowSuccess("تم تسجيل السحب بنجاح");
            WithdrawAmount = 0;
            WithdrawNotes = string.Empty;
            WithdrawDate = DateTime.Now;
            WithdrawInvestor = null;

            await LoadRecentWithdrawalsAsync();
            await RefreshInvestorsAsync();
            await LoadCashBoxesAsync();
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
        finally { IsBusy = false; }
    }

    // ══════════════════════════════════════════════════════
    // TAB 3: PROFIT DISTRIBUTION (توزيع أرباح المستثمرين)
    // ══════════════════════════════════════════════════════

    [ObservableProperty]
    private DateTime _distributionDate = DateTime.Now;

    [ObservableProperty]
    private decimal _distributableProfits;

    [ObservableProperty]
    private decimal _periodSales;

    [ObservableProperty]
    private decimal _periodCogs;

    [ObservableProperty]
    private decimal _periodExpenses;

    [ObservableProperty]
    private decimal _periodGrossProfit;

    [ObservableProperty]
    private decimal _periodOtherIncome;

    [ObservableProperty]
    private decimal _periodNetProfit;

    [ObservableProperty]
    private decimal _periodAlreadyDistributed;

    [ObservableProperty]
    private string _profitPeriodLabel = string.Empty;

    [ObservableProperty]
    private decimal _totalToDistribute;

    [ObservableProperty]
    private CashBox? _distributionCashBox;

    [ObservableProperty]
    private bool _isPreviewReady;

    public ObservableCollection<ProfitPreviewItem> ProfitPreviews { get; } = [];

    partial void OnDistributionDateChanged(DateTime value) => _ = ReloadDistributableProfitsAsync();

    private void ApplyProfitBreakdown(DistributableProfitBreakdown breakdown)
    {
        PeriodSales = breakdown.Sales;
        PeriodCogs = breakdown.CostOfGoodsSold;
        PeriodExpenses = breakdown.Expenses;
        PeriodGrossProfit = breakdown.GrossProfit;
        PeriodOtherIncome = breakdown.OtherIncome;
        PeriodNetProfit = breakdown.NetProfit;
        PeriodAlreadyDistributed = breakdown.AlreadyDistributedInPeriod;
        DistributableProfits = breakdown.DistributableAmount;
        ProfitPeriodLabel = breakdown.PeriodFrom.ToString("yyyy/MM");
    }

    [RelayCommand]
    private async Task PreviewDistributionAsync()
    {
        try
        {
            IsBusy = true;

            var breakdown = await _investorService.GetDistributableProfitsAsync(DistributionDate);
            ApplyProfitBreakdown(breakdown);

            if (DistributableProfits <= 0)
            {
                BeautifulMessageDialog.ShowWarning("لا توجد أرباح متاحة للتوزيع في الشهر المحدد");
                return;
            }

            var eligibilityDays = _featureFlags.InvestorProfitEligibility15Days ? 15 : 0;
            var previews = await _investorService.PreviewProfitDistributionAsync(
                DistributionDate, DistributableProfits, eligibilityDays);
            ProfitPreviews.Clear();
            foreach (var p in previews)
                ProfitPreviews.Add(p);

            TotalToDistribute = ProfitPreviews.Where(p => p.IsIncluded).Sum(p => p.ProfitAmount);
            IsPreviewReady = ProfitPreviews.Count > 0;

            if (!IsPreviewReady)
            {
                var hint = _featureFlags.InvestorProfitEligibility15Days
                    ? "لا يوجد مستثمرون مؤهلون (يجب مرور 15 يوم على الإيداع)"
                    : "لا يوجد مستثمرون مؤهلون للتوزيع";
                BeautifulMessageDialog.ShowWarning(hint);
            }
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task ReloadDistributableProfitsAsync()
    {
        try
        {
            IsBusy = true;
            var breakdown = await _investorService.GetDistributableProfitsAsync(DistributionDate);
            ApplyProfitBreakdown(breakdown);
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private void RecalculateTotal()
    {
        TotalToDistribute = ProfitPreviews.Where(p => p.IsIncluded).Sum(p => p.ProfitAmount);
    }

    [RelayCommand]
    private async Task ConfirmDistributionAsync()
    {
        if (DistributionCashBox is null)
        {
            BeautifulMessageDialog.ShowWarning("اختر القاصة");
            return;
        }

        RecalculateTotal();
        if (TotalToDistribute <= 0)
        {
            BeautifulMessageDialog.ShowWarning("لا يوجد مبلغ للتوزيع");
            return;
        }
        if (TotalToDistribute > DistributableProfits)
        {
            BeautifulMessageDialog.ShowWarning(
                $"إجمالي التوزيع ({TotalToDistribute:N0}) يتجاوز الأرباح القابلة ({DistributableProfits:N0}). عدّل المبالغ أو زد الأرباح القابلة.");
            return;
        }

        var confirmed = BeautifulMessageDialog.ShowConfirm(
                $"سيتم توزيع مبلغ {TotalToDistribute:N0} على المستثمرين المحددين\nهل تريد المتابعة؟");
            if (!confirmed) return;

        try
        {
            IsBusy = true;
            var distributionDate = DistributionDate;
            var included = ProfitPreviews.Where(p => p.IsIncluded && p.ProfitAmount > 0).ToList();

            await _investorService.DistributeProfitsAsync(
                distributionDate, DistributionCashBox.Id,
                DistributableProfits, ProfitPreviews);

            StageProfitWhatsApp(included, distributionDate);

            BeautifulMessageDialog.ShowSuccess("تم توزيع الأرباح بنجاح");

            ProfitPreviews.Clear();
            IsPreviewReady = false;
            TotalToDistribute = 0;
            ApplyProfitBreakdown(await _investorService.GetDistributableProfitsAsync(DistributionDate));

            await RefreshInvestorsAsync();
            await LoadCashBoxesAsync();
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task PrintDistributionPreviewAsync()
    {
        if (ProfitPreviews.Count == 0) return;

        try
        {
            IsBusy = true;
            await Dispatcher.Yield(DispatcherPriority.Render);
            var included = ProfitPreviews.Where(p => p.IsIncluded).ToList();
            var document = InvestorsDocumentBuilder.BuildDistributionPreview(new InvestorDistributionPreviewPrintModel
            {
                DistributionDate = DistributionDate,
                DistributableProfits = DistributableProfits,
                TotalToDistribute = TotalToDistribute,
                Rows = included
            });
            IsBusy = false;
            DocumentPrintHelper.PrintWithPreview(
                document,
                $"معاينة توزيع أرباح - {DistributionDate:yyyy/MM/dd}",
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

    // ══════════════════════════════════════════════════════
    // TAB 4: PROFIT STATEMENT (كشف أرباح المستثمر)
    // ══════════════════════════════════════════════════════

    [ObservableProperty]
    private Investor? _statementInvestor;

    [ObservableProperty]
    private decimal _statementTotalProfits;

    [ObservableProperty]
    private decimal _statementCurrentDeposit;

    public ObservableCollection<ProfitDistributionDetail> StatementDetails { get; } = [];

    partial void OnStatementInvestorChanged(Investor? value) => _ = LoadStatementAsync();

    private async Task LoadStatementAsync()
    {
        StatementDetails.Clear();
        StatementTotalProfits = 0;
        StatementCurrentDeposit = 0;

        if (StatementInvestor is null) return;

        try
        {
            IsBusy = true;
            var details = await _investorService.GetProfitDetailsForInvestorAsync(StatementInvestor.Id);
            foreach (var d in details)
                StatementDetails.Add(d);

            StatementTotalProfits = await _investorService.GetTotalProfitsEarnedAsync(StatementInvestor.Id);
            StatementCurrentDeposit = StatementInvestor.TotalDeposit;
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task PrintStatementAsync()
    {
        if (StatementInvestor is null || StatementDetails.Count == 0) return;

        try
        {
            IsBusy = true;
            await Dispatcher.Yield(DispatcherPriority.Render);
            var document = InvestorsDocumentBuilder.BuildProfitStatement(new InvestorProfitStatementPrintModel
            {
                InvestorName = StatementInvestor.Name,
                InvestorPhone = StatementInvestor.Phone,
                CurrentDeposit = StatementCurrentDeposit,
                TotalProfits = StatementTotalProfits,
                Rows = StatementDetails.Select(d => new InvestorStatementPrintRow
                {
                    Date = d.ProfitDistribution.Date,
                    ProfitPercentage = d.ProfitPercentage,
                    Amount = d.Amount
                }).ToList()
            });
            IsBusy = false;
            DocumentPrintHelper.PrintWithPreview(
                document,
                $"كشف أرباح - {StatementInvestor.Name}",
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

    [RelayCommand]
    private void ExportStatement()
    {
        if (StatementInvestor is null || StatementDetails.Count == 0) return;

        var columns = new[] { "التاريخ", "النسبة %", "المبلغ" };
        var rows = StatementDetails.Select(d => new object[]
        {
            d.ProfitDistribution.Date.ToString("yyyy/MM/dd"),
            d.ProfitPercentage.ToString("N2"),
            d.Amount.ToString("N0")
        }).ToList();

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "Excel Files|*.xlsx",
            FileName = $"كشف_أرباح_{StatementInvestor.Name}_{DateTime.Now:yyyyMMdd}.xlsx"
        };
        if (dialog.ShowDialog() == true)
        {
            _exportService.ExportToExcel(dialog.FileName, "كشف أرباح", columns, (IList<object[]>)rows);
            BeautifulMessageDialog.ShowSuccess("تم التصدير بنجاح");
        }
    }

    // ══════════════════════════════════════════════════════
    // INITIALIZATION
    // ══════════════════════════════════════════════════════

    public override async Task InitializeAsync()
    {
        IsBusy = true;
        try
        {
            LoadPermissions(_currentUserService, "Investors");

            await LoadCustomFieldDefinitionsAsync();
            await ResetCustomFieldEditorsAsync(null);
            await RefreshAllAsync();
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task RefreshAllAsync()
    {
        var wasBusy = IsBusy;
        if (!wasBusy) IsBusy = true;
        try
        {
            await RefreshInvestorsAsync();
            await LoadCashBoxesAsync();
            await LoadRecentDepositsAsync();
            await LoadRecentWithdrawalsAsync();
            ApplyProfitBreakdown(await _investorService.GetDistributableProfitsAsync(DistributionDate));
            if (StatementInvestor is not null)
                await LoadStatementAsync();
        }
        finally
        {
            if (!wasBusy) IsBusy = false;
        }
    }

    public async Task RefreshInvestorsAsync()
    {
        await LoadInvestorsAsync();
        await LoadInvestorsListAsync();
    }

    private void SelectInvestorInLists(int? investorId)
    {
        if (investorId is not int id) return;
        var investor = InvestorsList.FirstOrDefault(i => i.Id == id);
        if (investor is null) return;
        SelectedInvestor = Investors.FirstOrDefault(i => i.Id == id);
        DepositInvestor = investor;
        WithdrawInvestor = investor;
        StatementInvestor = investor;
    }

    private async Task LoadInvestorsAsync()
    {
        var investors = await _investorService.GetAllInvestorsAsync();
        Investors.Clear();
        foreach (var inv in investors)
        {
            var totalProfits = await _investorService.GetTotalProfitsEarnedAsync(inv.Id);
            Investors.Add(new InvestorRow
            {
                Id = inv.Id,
                Name = inv.Name,
                Phone = inv.Phone,
                TotalDeposit = inv.TotalDeposit,
                ProfitPercentage = inv.ProfitPercentage,
                TotalProfitsEarned = totalProfits,
                CustomFieldsJson = inv.CustomFieldsJson
            });
        }
    }

    private async Task LoadInvestorsListAsync()
    {
        var investors = await _investorService.GetAllInvestorsAsync();
        InvestorsList.Clear();
        foreach (var inv in investors)
            InvestorsList.Add(inv);
    }

    private async Task LoadCashBoxesAsync()
    {
        var cashBoxes = await _unitOfWork.CashBoxes.GetAllAsync();
        CashBoxes.Clear();
        foreach (var cb in cashBoxes)
            CashBoxes.Add(cb);
    }

    private async Task LoadRecentDepositsAsync()
    {
        var deposits = await _investorService.GetRecentDepositsAsync();
        RecentDeposits.Clear();
        foreach (var d in deposits)
            RecentDeposits.Add(d);
    }

    private async Task LoadRecentWithdrawalsAsync()
    {
        var withdrawals = await _investorService.GetRecentWithdrawalsAsync();
        RecentWithdrawals.Clear();
        foreach (var w in withdrawals)
            RecentWithdrawals.Add(w);
    }
}

/// <summary>Display row for investor list with calculated TotalProfitsEarned</summary>
public class InvestorRow
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public decimal TotalDeposit { get; set; }
    public decimal ProfitPercentage { get; set; }
    public decimal TotalProfitsEarned { get; set; }
    public string? CustomFieldsJson { get; set; }
}
