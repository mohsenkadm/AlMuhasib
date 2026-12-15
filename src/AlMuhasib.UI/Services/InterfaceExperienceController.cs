using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Core.Models.Ux;

namespace AlMuhasib.UI.Services;

/// <summary>يحفظ نمط الواجهة ومربعات لوحة التحكم ويرسل إشعاراً واحداً عند أي تغيير.</summary>
public sealed class InterfaceExperienceController
{
    private readonly IUserPreferencesService _preferences;

    public InterfaceExperienceController(IUserPreferencesService preferences) => _preferences = preferences;

    public event EventHandler? Changed;

    public UserInterfaceProfile? ProfileFor(int userId) =>
        InterfaceExperienceLogic.Find(_preferences.Current, userId);

    public void Choose(int userId, InterfaceExperienceMode mode)
    {
        _preferences.Update(prefs => InterfaceExperienceLogic.Choose(prefs, userId, mode));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void SetMode(int userId, InterfaceExperienceMode mode)
    {
        _preferences.Update(prefs => InterfaceExperienceLogic.Choose(prefs, userId, mode));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void SaveTiles(int userId, IReadOnlyList<SimpleDashboardTilePreference> tiles)
    {
        _preferences.Update(prefs =>
        {
            var profile = InterfaceExperienceLogic.GetOrCreate(prefs, userId);
            profile.HasChosenInterfaceMode = true;
            profile.Tiles = tiles.Select(InterfaceExperienceLogic.Copy).ToList();
        });
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void ResetTiles(int userId)
    {
        _preferences.Update(prefs =>
        {
            var profile = InterfaceExperienceLogic.GetOrCreate(prefs, userId);
            profile.Tiles = [];
        });
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
