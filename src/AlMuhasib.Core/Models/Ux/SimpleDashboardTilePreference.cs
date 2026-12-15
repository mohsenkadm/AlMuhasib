namespace AlMuhasib.Core.Models.Ux;

/// <summary>موضع واحد في شبكة لوحة التحكم البسيطة. الموضع الفارغ يبقى محفوظاً ليحفظ الترتيب.</summary>
public class SimpleDashboardTilePreference
{
    public int Slot { get; set; }
    public bool IsEmpty { get; set; }
    public string PageKey { get; set; } = "";
    public string? DisplayName { get; set; }
    public string? IconKind { get; set; }
    public string? GradientStart { get; set; }
    public string? GradientEnd { get; set; }
}
