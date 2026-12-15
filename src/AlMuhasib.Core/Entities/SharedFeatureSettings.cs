namespace AlMuhasib.Core.Entities;

/// <summary>
/// إعدادات الميزات المشتركة على مستوى الشركة (صف واحد).
/// المصدر الأساسي لكل الحاسبات المتصلة بنفس قاعدة البيانات.
/// التخزين مرن عبر JSON حتى تُضاف ميزات جديدة دون Migration لكل عمود.
/// </summary>
public class SharedFeatureSettings : BaseEntity
{
    public const int SingletonId = 1;

    /// <summary>مستند JSON يحتوي الأعلام والإعدادات المشتركة.</summary>
    public string SettingsJson { get; set; } = "{}";

    /// <summary>رقم مراجعة يزيد مع كل حفظ ناجح — للـ polling والمزامنة.</summary>
    public long Revision { get; set; }

    /// <summary>اسم الجهاز/المستخدم الذي أجرى آخر تعديل (للتشخيص وحل التعارض).</summary>
    public string? LastModifiedMachine { get; set; }
}
