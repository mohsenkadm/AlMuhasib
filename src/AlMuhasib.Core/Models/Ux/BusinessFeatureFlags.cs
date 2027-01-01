namespace AlMuhasib.Core.Models.Ux;

/// <summary>
/// تفعيل/إلغاء الميزات المحاسبية وقوالب السوق.
/// المصدر الأساسي: جدول SharedFeatureSettings في قاعدة البيانات (مشترك بين الحاسبات).
/// ملف user-preferences.json يبقى مرآة Cache محلية فقط.
/// </summary>
public class BusinessFeatureFlags
{
    /// <summary>نظام الأقساط (فواتير، تحصيل، تقارير، إجراءات سريعة) — مفعّل افتراضياً.</summary>
    public bool Installments { get; set; } = true;

    public bool PurchaseReturns { get; set; }

    /// <summary>مرتجع مبيعات — معطّل افتراضياً.</summary>
    public bool SalesReturns { get; set; }

    public bool WarehouseTransfers { get; set; }
    public bool UnitsOfMeasure { get; set; }

    /// <summary>وزن المادة على المنتج وكارد وزن الفاتورة — معطّل افتراضياً.</summary>
    public bool MenuWeight { get; set; }

    public bool ExpiryTracking { get; set; }
    public bool SerialNumbers { get; set; }

    /// <summary>عرض سعر المنتجات — مفعّل افتراضياً (لا يغيّر التفضيلات المحفوظة مسبقاً).</summary>
    public bool ProductPricingEnabled { get; set; } = true;

    /// <summary>تحديث سعر الشراء من فاتورة مشتريات عند الإنشاء — معطّل افتراضياً.</summary>
    public bool UpdateProductPriceOnPurchase { get; set; }

    /// <summary>تحديث سعر البيع من فاتورة مشتريات عند الإنشاء — معطّل افتراضياً.</summary>
    public bool UpdateSalePriceOnPurchase { get; set; }

    /// <summary>عند حفظ فاتورة مشتريات: اقتراح إضافة الأسماء غير الموجودة كمنتجات قبل الحفظ — معطّل افتراضياً.</summary>
    public bool AddMissingProductsOnPurchase { get; set; }

    /// <summary>مصاريف مشتريات في فاتورة المشتريات — معطّل افتراضياً.</summary>
    public bool PurchaseExpenses { get; set; }

    /// <summary>تقسيم مصاريف المشتريات على منتجات الفاتورة وإضافتها لسعر الشراء — معطّل افتراضياً.</summary>
    public bool AllocatePurchaseExpensesToProducts { get; set; }

    /// <summary>إرسال واتساب عبر API بدل سطح المكتب — معطّل افتراضياً (سطح المكتب يبقى فعّالاً).</summary>
    public bool WhatsAppApiMessaging { get; set; }

    /// <summary>تفعيل الخصم على المنتجات والفواتير (بيع/أقساط/POS) — معطّل افتراضياً.</summary>
    public bool ProductDiscountEnabled { get; set; }

    /// <summary>نظام الولاء (نقاط زبائن + استبدال كخصم) — معطّل افتراضياً.</summary>
    public bool LoyaltySystem { get; set; }

    /// <summary>عروض المنتجات (اشترِ X واحصل على Y مجاناً) — معطّل افتراضياً.</summary>
    public bool ProductOffers { get; set; }

    /// <summary>أجور النقل في فواتير البيع والشراء والأقساط — معطّل افتراضياً.</summary>
    public bool TransportFees { get; set; }

    /// <summary>تنوع العملات (دينار/دولار) — معطّل افتراضياً. العملة الأساسية دينار.</summary>
    public bool MultiCurrency { get; set; }

    /// <summary>نسخة فاتورة للمخزن بدون مبالغ + اختيار سائق للتوصيل — معطّل افتراضياً.</summary>
    public bool WarehouseInvoiceAndDriver { get; set; }

    /// <summary>نظام المندوبين (ملفات، عمولات، أهداف، تحصيلات، تقارير) — معطّل افتراضياً.</summary>
    public bool SalesRepresentatives { get; set; }

    public bool DamageInvoices { get; set; }

    /// <summary>فواتير عرض السعر — معطّل افتراضياً (بدون تأثير على المخزن أو الحسابات).</summary>
    public bool PriceQuotes { get; set; }

    public bool TemplateMobileShop { get; set; }
    public bool TemplateClothing { get; set; }
    public bool TemplateConstruction { get; set; }
    public bool TemplatePharmacy { get; set; }

    /// <summary>معرض سيارات — حقول نوع السيارة والشاصي واللون والركاب واللوحة على المنتج — معطّل افتراضياً.</summary>
    public bool CarShowroom { get; set; }

    /// <summary>زر تسديد الفواتير الآجلة في تقارير المبيعات/المشتريات — مفعّل افتراضياً.</summary>
    public bool SettleCreditInvoicesInReports { get; set; } = true;

    /// <summary>توزيع أرباح المستثمرين يشترط مرور 15 يوماً على الإيداع — مفعّل افتراضياً.</summary>
    public bool InvestorProfitEligibility15Days { get; set; } = true;

    /// <summary>
    /// يجوز البيع بكميات بالسالب (بدون تحقق من رصيد المخزن في البيع/الكاشير/الأقساط) —
    /// معطّل افتراضياً. عند التفعيل قد تصبح كمية المخزن سالبة.
    /// </summary>
    public bool AllowNegativeStockSales { get; set; }

    /// <summary>قصة النشاط الشهرية — معطّلة افتراضياً.</summary>
    public bool MonthlyBusinessStory { get; set; }

    /// <summary>الموارد البشرية (شيفتات، حضور، إجازات، رواتب) — معطّلة افتراضياً.</summary>
    public bool HrManagement { get; set; }
}
