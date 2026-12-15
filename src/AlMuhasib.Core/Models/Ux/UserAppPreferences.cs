using AlMuhasib.Core.Models;

namespace AlMuhasib.Core.Models.Ux;

public class UserAppPreferences
{
    public bool IsDarkTheme { get; set; }
    public double FontScale { get; set; } = 1.0;

    /// <summary>عائلة خط الواجهة. فارغ أو Cairo = الخط الافتراضي المضمّن.</summary>
    public string? UiFontFamily { get; set; }

    /// <summary>زوم منطقة محتوى الشاشة الرئيسية (مثل متصفح كروم)، 1.0 = 100%.</summary>
    public double MainContentZoom { get; set; } = 1.0;

    /// <summary>عرض القائمة الجانبية وهي مفتوحة، بالبكسل. يُقيَّد بين 220 و 480.</summary>
    public double SidebarExpandedWidth { get; set; } = 280;
    public List<string> HiddenMenuScreens { get; set; } = [];
    public List<string> PinnedMenuScreens { get; set; } = [];

    /// <summary>قوالب فواتير محفوظة (مبيعات، مشتريات، أقساط).</summary>
    public List<InvoiceTemplate> InvoiceTemplates { get; set; } = [];

    /// <summary>عميل افتراضي لفاتورة مبيعات جديدة.</summary>
    public int? DefaultSalesCustomerId { get; set; }

    /// <summary>مورد افتراضي لفاتورة مشتريات جديدة.</summary>
    public int? DefaultPurchaseSupplierId { get; set; }

    /// <summary>عميل افتراضي لفاتورة أقساط جديدة.</summary>
    public int? DefaultInstallmentCustomerId { get; set; }

    /// <summary>هل أكمل المستخدم جولة التعريف بالميزات.</summary>
    public bool HasCompletedFeatureTour { get; set; }

    /// <summary>آخر شهر عُرضت فيه القصة تلقائياً، مثل 2026-03.</summary>
    public string? LastAutoMonthlyStoryKey { get; set; }

    /// <summary>
    /// مفاتيح شرائح القصة المشاهَدة محلياً:
    /// {userId}:{periodKind}:{anchorFrom:yyyy-MM}:{slideKind}
    /// </summary>
    public List<string> SeenMonthlyStoryKeys { get; set; } = [];

    /// <summary>مخزن افتراضي لشاشة البيع السريع.</summary>
    public int? DefaultPosWarehouseId { get; set; }

    /// <summary>قاصة افتراضية لشاشة البيع السريع.</summary>
    public int? DefaultPosCashBoxId { get; set; }

    /// <summary>معرّفات المنتجات المفضلة (POS والبيع السريع).</summary>
    public List<int> FavoriteProductIds { get; set; } = [];

    /// <summary>ملف العمل لتبسيط الشريط السريع.</summary>
    public WorkspaceProfile WorkspaceProfile { get; set; } = WorkspaceProfile.Full;

    /// <summary>تفعيل أصوات التفاعل (حفظ، حذف، تنبيه، إلخ).</summary>
    public bool SoundEnabled { get; set; } = true;

    public BusinessFeatureFlags FeatureFlags { get; set; } = new();
    public WhatsAppApiSettings WhatsAppApi { get; set; } = new();
    public BackupPreferences Backup { get; set; } = new();
    public ReminderPreferences Reminders { get; set; } = new();

    /// <summary>قفل الشاشة بعد دقائق خمول (0 = معطّل).</summary>
    public int IdleLockMinutes { get; set; }

    /// <summary>الحد الأدنى لمبلغ التقسيط من POS.</summary>
    public decimal PosMinInstallmentAmount { get; set; } = 50_000m;

    /// <summary>وضع عرض القوائم (جدول / بطاقات) لكل شاشة بيانات رئيسية.</summary>
    public Dictionary<string, MasterDataListViewMode> ListViewModes { get; set; } = [];

    /// <summary>تصغير لوحة خطوات معالج النقل لتوسيع مساحة الإدخال.</summary>
    public bool MigrationWizardStepsPanelCollapsed { get; set; }

    /// <summary>آخر كلمات البحث عن واجهات النظام من شريط العنوان.</summary>
    public List<string> RecentMenuSearches { get; set; } = [];

    /// <summary>آخر تصميم محفوظ لبطاقات الأسعار.</summary>
    public PriceLabelDesign PriceLabelDesign { get; set; } = new();

    /// <summary>نمط الواجهة وتخصيص لوحة التحكم البسيطة لكل مستخدم.</summary>
    public List<UserInterfaceProfile> InterfaceProfiles { get; set; } = [];
}
