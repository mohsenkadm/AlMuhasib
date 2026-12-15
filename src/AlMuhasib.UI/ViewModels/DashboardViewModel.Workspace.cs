using System.Collections.ObjectModel;
using System.Globalization;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Core.Models.MonthlyBusinessStory;
using AlMuhasib.UI.Models;
using AlMuhasib.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using MaterialDesignThemes.Wpf;

namespace AlMuhasib.UI.ViewModels;

public partial class DashboardViewModel
{
    private readonly ICurrentUserService _currentUserService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPricingTypeService _pricingTypeService;
    private readonly IUserPreferencesService _userPreferences;

    [ObservableProperty] private bool _showDashboardQuickSales = true;
    [ObservableProperty] private bool _showDashboardQuickPurchase = true;
    [ObservableProperty] private bool _showDashboardQuickInstallment = true;
    [ObservableProperty] private bool _showDashboardQuickWarehouseReport;
    [ObservableProperty] private bool _showDashboardQuickProducts;
    [ObservableProperty] private bool _showDashboardQuickAddProduct;
    [ObservableProperty] private bool _showDashboardQuickCustomers;
    [ObservableProperty] private bool _showDashboardQuickAddCustomer;
    [ObservableProperty] private bool _showDashboardQuickSuppliers;
    [ObservableProperty] private bool _showDashboardQuickAddSupplier;
    [ObservableProperty] private bool _showDashboardQuickDailySales;
    [ObservableProperty] private bool _showDashboardQuickDailyOperations;
    [ObservableProperty] private bool _showCollectionDashboard;
    [ObservableProperty] private bool _showInstallmentStats = true;
    [ObservableProperty] private bool _showTodayPurchases = true;
    [ObservableProperty] private bool _showNetProfit = true;
    [ObservableProperty] private bool _showInvestorStats = true;
    [ObservableProperty] private bool _showFinanceCharts = true;
    [ObservableProperty] private bool _showMonthlyStoryRing;
    [ObservableProperty] private string _storyCompanyName = "المحلك";
    [ObservableProperty] private string _storyCompanyInitials = "ق";
    [ObservableProperty] private byte[]? _storyLogoBytes;

    public ObservableCollection<DashboardStoryRingItem> StoryRings { get; } = [];

    // ── إعداد النظام / معالج النقل ─────────────────────────
    [ObservableProperty] private bool _showSetupProgress;
    [ObservableProperty] private int _setupCompletedSteps;
    [ObservableProperty] private int _setupTotalSteps;
    [ObservableProperty] private double _setupProgressPercent;
    [ObservableProperty] private string _setupProgressText = string.Empty;
    [ObservableProperty] private string _setupRemainingText = string.Empty;

    public ObservableCollection<SetupProgressDot> SetupProgressDots { get; } = [];

    private void ApplyDashboardProfile()
    {
        // ملف العمل (كاشير/محاسب) يخصّص شريط المساعد السريع فقط.
        // لوحة التحكم تعرض كل الإحصائيات والإجراءات؛ الصلاحيات تحدّد الظهور.
        var installmentsEnabled = _featureFlags.Installments;
        ShowDashboardQuickSales = _currentUserService.CanView("SaleInvoice")
            || _currentUserService.CanView(ScreenPermissionRegistry.CashierPos);
        ShowDashboardQuickPurchase = _currentUserService.CanView("PurchaseInvoice");
        ShowDashboardQuickInstallment = installmentsEnabled && _currentUserService.CanView("InstallmentInvoice");
        ShowDashboardQuickWarehouseReport = _currentUserService.CanView("Reports");
        ShowDashboardQuickProducts = _currentUserService.CanView("Products");
        ShowDashboardQuickAddProduct = CanQuickAdd("Products");
        ShowDashboardQuickCustomers = _currentUserService.CanView("Customers");
        ShowDashboardQuickAddCustomer = CanQuickAdd("Customers");
        ShowDashboardQuickSuppliers = _currentUserService.CanView("Suppliers");
        ShowDashboardQuickAddSupplier = CanQuickAdd("Suppliers");
        ShowDashboardQuickDailySales = _currentUserService.CanView("Reports");
        ShowDashboardQuickDailyOperations = _currentUserService.CanView(ScreenPermissionRegistry.DailyOperationsReport)
            || _currentUserService.CanView("Reports");
        ShowCollectionDashboard = installmentsEnabled && _currentUserService.CanView("Installments");
        ShowInstallmentStats = installmentsEnabled;

        ShowTodayPurchases = true;
        ShowNetProfit = true;
        ShowInvestorStats = true;
        ShowFinanceCharts = true;

        ShowMonthlyStoryRing = _featureFlags.MonthlyBusinessStory
            && (_currentUserService.IsAdmin
                || _currentUserService.CanView(ScreenPermissionRegistry.MonthlyBusinessStory));
        RefreshStoryRingBranding();
        RebuildStoryRings();
    }

    private void RefreshStoryRingBranding()
    {
        var branding = AlMuhasib.Core.PrintBrandingProvider.Current;
        StoryCompanyName = string.IsNullOrWhiteSpace(branding.CompanyName)
            ? "قصة الشهر"
            : branding.CompanyName.Trim();

        StoryLogoBytes = branding.HasThermalLogo
            ? branding.ThermalLogoData
            : branding.ShowHeaderImage && branding.HeaderImageData is { Length: > 0 }
                ? branding.HeaderImageData
                : null;

        var words = StoryCompanyName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        StoryCompanyInitials = words.Length == 0
            ? "ق"
            : string.Concat(words.Take(2).Select(w => char.ToUpperInvariant(w[0])));
    }

    private void RebuildStoryRings()
    {
        StoryRings.Clear();
        if (!ShowMonthlyStoryRing)
            return;

        var canViewReports = _currentUserService.IsAdmin
            || _currentUserService.CanView(ScreenPermissionRegistry.Reports);
        var periodFrom = MonthlyBusinessStoryPeriodHelper.Resolve(StoryPeriodKind.Month).From;
        var userId = _currentUserService.UserId ?? 0;
        var seen = _userPreferences.Current.SeenMonthlyStoryKeys;

        bool IsSeen(StorySlideKind kind)
        {
            if (userId <= 0)
                return false;
            var key = MonthlyStorySeenKeys.Build(userId, StoryPeriodKind.Month, periodFrom, kind);
            return seen.Contains(key, StringComparer.Ordinal);
        }

        void AddRing(string title, PackIconKind icon, StorySlideKind kind, string accent) =>
            StoryRings.Add(new DashboardStoryRingItem
            {
                Title = title,
                Icon = icon,
                SlideKind = kind,
                AccentHex = accent,
                IsSeen = IsSeen(kind)
            });

        AddRing("المحل", PackIconKind.StorefrontOutline, StorySlideKind.Opening, "#F58529");
        AddRing("المبيعات", PackIconKind.CashMultiple, StorySlideKind.TotalSales, "#DD2A7B");
        AddRing("اليومي", PackIconKind.ChartLine, StorySlideKind.DailySales, "#8134AF");
        AddRing("المنتجات", PackIconKind.PackageVariantClosed, StorySlideKind.TopProducts, "#515BD4");
        AddRing("الزبون", PackIconKind.AccountStarOutline, StorySlideKind.GoldenCustomer, "#F5B301");
        AddRing("الديون", PackIconKind.HandCoinOutline, StorySlideKind.Debts, "#F59E0B");

        if (canViewReports)
        {
            AddRing("المشتريات", PackIconKind.CartOutline, StorySlideKind.Purchases, "#0EA5E9");
            AddRing("المصروفات", PackIconKind.CashMinus, StorySlideKind.Expenses, "#EF4444");
            AddRing("الصندوق", PackIconKind.CashRegister, StorySlideKind.CashFlow, "#14B8A6");
            AddRing("طرق الدفع", PackIconKind.CreditCardOutline, StorySlideKind.PaymentMix, "#8B5CF6");
        }

        AddRing("الذروة", PackIconKind.ClockOutline, StorySlideKind.PeakHours, "#F97316");
        AddRing("المخزون", PackIconKind.Warehouse, StorySlideKind.Inventory, "#10B981");

        if (canViewReports)
            AddRing("الربح", PackIconKind.Finance, StorySlideKind.NetProfit, "#22C55E");

        AddRing("الخلاصة", PackIconKind.PartyPopper, StorySlideKind.Closing, "#6366F1");
    }

    /// <summary>يُستدعى بعد مشاهدة شريحة لإعادة طلاء حدود الحلقات.</summary>
    public void RefreshStoryRingSeenState() => RebuildStoryRings();

    private bool CanQuickAdd(string screenName) =>
        _currentUserService.CanView(screenName)
        && _currentUserService.CanAdd(screenName)
        && !_currentUserService.IsViewOnly(screenName);

    /// <summary>
    /// يحسب تقدّم إعداد النظام بما يطابق خطوات معالج النقل (١١ خطوة).
    /// الخطوات الاختيارية لا تمنع إخفاء الشريط إن اكتملت الأساسيات.
    /// </summary>
    private async Task RefreshSetupProgressAsync()
    {
        try
        {
            var hasCapital = await _unitOfWork.CapitalEntries.AnyAsync();
            var hasCategories = await _unitOfWork.Categories.AnyAsync();
            var hasWarehouses = await _unitOfWork.Warehouses.AnyAsync();
            var hasPricing = (await _pricingTypeService.GetActiveAsync()).Count > 0;
            var hasProducts = await _unitOfWork.Products.AnyAsync();
            var hasCash = await _unitOfWork.CashBoxes.AnyAsync() || await _unitOfWork.BankAccounts.AnyAsync();
            var hasInvestors = await _unitOfWork.Investors.AnyAsync();
            var hasCustomers = await _unitOfWork.Customers.AnyAsync();
            var hasSuppliers = await _unitOfWork.Suppliers.AnyAsync();
            var hasExpenseTypes = await _unitOfWork.ExpenseTypes.AnyAsync();
            var hasInstallments = await _unitOfWork.InstallmentPlans.AnyAsync();

            // الترتيب والعدد مطابقان لمعالج النقل — Required = يمنع إخفاء الشريط
            var checks = new (string Label, bool Done, bool Required)[]
            {
                ("الفروع ورأس المال", hasCapital, true),
                ("التصنيفات", hasCategories, false),
                ("المخازن", hasWarehouses, true),
                ("أنواع التسعير", hasPricing, true),
                ("المنتجات", hasProducts, false),
                ("القاصات والمصرف", hasCash, false),
                ("المستثمرون", hasInvestors, false),
                ("العملاء", hasCustomers, false),
                ("الموردون", hasSuppliers, false),
                ("أنواع المصاريف", hasExpenseTypes, false),
                ("الأقساط", hasInstallments, false),
            };

            var total = checks.Length;
            var done = checks.Count(c => c.Done);
            var remainingAll = total - done;
            var requiredRemaining = checks.Count(c => c.Required && !c.Done);

            // رقم الخطوة الحالية = أول خطوة غير مكتملة (١-based) كما في المعالج
            var currentIndex = Array.FindIndex(checks, c => !c.Done);
            var displayStep = currentIndex >= 0 ? currentIndex + 1 : total;

            SetupTotalSteps = total;
            SetupCompletedSteps = done;
            SetupProgressPercent = total == 0
                ? 100
                : Math.Round(done * 100.0 / total, 1);

            // أخفِ الشريط عند اكتمال الأساسيات (فروع/رأس مال + مخازن + تسعير)
            ShowSetupProgress = requiredRemaining > 0;

            SetupProgressText = requiredRemaining > 0
                ? $"الخطوة {ToArabicNumeral(displayStep)} من {ToArabicNumeral(total)}"
                : $"اكتمل الإعداد الأساسي ({ToArabicNumeral(done)}/{ToArabicNumeral(total)})";

            SetupRemainingText = requiredRemaining <= 0
                ? "اكتمل إعداد النظام"
                : remainingAll <= 0
                    ? "اكتمل إعداد النظام"
                    : remainingAll == 1
                        ? "متبقي خطوة واحدة"
                        : remainingAll == 2
                            ? "متبقي خطوتان"
                            : $"متبقي {ToArabicNumeral(remainingAll)} خطوات";

            SetupProgressDots.Clear();
            for (var i = 0; i < checks.Length; i++)
            {
                SetupProgressDots.Add(new SetupProgressDot
                {
                    IsCompleted = checks[i].Done,
                    IsCurrent = currentIndex >= 0 && i == currentIndex,
                    ToolTip = checks[i].Required
                        ? checks[i].Label
                        : $"{checks[i].Label} (اختياري)"
                });
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Dashboard] Setup progress: {ex.Message}");
            ShowSetupProgress = false;
        }
    }

    private static string ToArabicNumeral(int n) => n switch
    {
        1 => "١", 2 => "٢", 3 => "٣", 4 => "٤", 5 => "٥", 6 => "٦",
        7 => "٧", 8 => "٨", 9 => "٩", 10 => "١٠", 11 => "١١", 12 => "١٢",
        _ => n.ToString(CultureInfo.InvariantCulture)
    };
}

public sealed class SetupProgressDot
{
    public bool IsCompleted { get; init; }
    public bool IsCurrent { get; init; }
    public string ToolTip { get; init; } = string.Empty;
}
