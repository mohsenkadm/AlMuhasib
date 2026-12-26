using System.IO;
using System.Text.Json;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Core.Models.Ux;

namespace Qaid.Widgets.Runtime;

public sealed class WidgetSystemProfileService : ISystemProfileService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly SystemProfile _current;

    public WidgetSystemProfileService()
    {
        var path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AlMuhasib",
            "system-profile.json");
        _current = Load(path);
    }

    public SystemProfile Current => _current;
    public bool IsFirstRun => !_current.IsConfigured;
    public ApplicationSystemType ActiveSystem => _current.SelectedSystem ?? ApplicationSystemType.Accounting;

    public string ActiveDatabaseName => ActiveSystem switch
    {
        ApplicationSystemType.CarContracts => "AlMuhasibCarContractsDb",
        ApplicationSystemType.HotelManagement => "AlMuhasibHotelsDb",
        ApplicationSystemType.CarTrading => "AlMuhasibCarTradingDb",
        ApplicationSystemType.RealEstateContracts => "AlMuhasibRealEstateDb",
        ApplicationSystemType.GoldShop => "AlMuhasibGoldShopDb",
        ApplicationSystemType.CustomsClearance => "AlMuhasibCustomsDb",
        _ => "AlMuhasibDb"
    };

    public void SaveSelection(ApplicationSystemType system, DeploymentMode deploymentMode = DeploymentMode.Standalone, string? branchDisplayName = null, bool isDuhokBranch = false)
        => throw new NotSupportedException();

    public void ChangeSystem(ApplicationSystemType system) => throw new NotSupportedException();
    public void UpdateDeploymentMode(DeploymentMode mode, string? branchDisplayName = null) => throw new NotSupportedException();

    private static SystemProfile Load(string path)
    {
        try
        {
            if (!File.Exists(path))
                return new SystemProfile();
            return JsonSerializer.Deserialize<SystemProfile>(File.ReadAllText(path), JsonOptions) ?? new SystemProfile();
        }
        catch
        {
            return new SystemProfile();
        }
    }
}
