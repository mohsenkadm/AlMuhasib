namespace AlMuhasib.Core.Models.Ux;

/// <summary>إعدادات الواجهة الخاصة بمستخدم واحد داخل النظام.</summary>
public class UserInterfaceProfile
{
    public int UserId { get; set; }
    public bool HasChosenInterfaceMode { get; set; }
    public InterfaceExperienceMode Mode { get; set; } = InterfaceExperienceMode.Advanced;
    public List<SimpleDashboardTilePreference> Tiles { get; set; } = [];
}
