using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.UI.Services;
using Qaid.Widgets.Config;
using Qaid.Widgets.Hosting;
using Qaid.Widgets.Models;

namespace AlMuhasib.UI.Services;

public sealed class DesktopWidgetCoordinator
{
    private readonly CurrentUserService _currentUser;
    private readonly IBranchContext _branchContext;
    private readonly ISystemProfileService _systemProfile;
    private readonly WidgetConfigStore _store = new();

    public DesktopWidgetCoordinator(
        CurrentUserService currentUser,
        IBranchContext branchContext,
        ISystemProfileService systemProfile)
    {
        _currentUser = currentUser;
        _branchContext = branchContext;
        _systemProfile = systemProfile;
    }

    public bool IsAccounting => _systemProfile.ActiveSystem == ApplicationSystemType.Accounting;

    public WidgetUserLayout LoadCurrentLayout()
    {
        var userId = _currentUser.UserId ?? 0;
        return _store.LoadOrCreate(userId, _currentUser.Username);
    }

    public Dictionary<string, WidgetSnapshot> LoadCache()
    {
        var userId = _currentUser.UserId ?? 0;
        return _store.LoadCache(userId);
    }

    public void SaveLayout(WidgetUserLayout layout)
    {
        layout.UserId = _currentUser.UserId ?? layout.UserId;
        layout.Username = _currentUser.Username;
        _store.Save(layout);
        WidgetHostProcess.ApplyWindowsStartup(layout.Settings.StartWithWindows);
        WidgetHostProcess.NotifyHost();
    }

    public void PersistSession()
    {
        if (_currentUser.UserId is not int userId)
            return;

        _store.SaveSession(new WidgetSessionInfo
        {
            UserId = userId,
            Username = _currentUser.Username,
            FullName = _currentUser.FullName,
            Role = _currentUser.Role.ToString(),
            BranchId = _branchContext.CurrentBranchId,
            BranchName = _branchContext.CurrentBranchName,
            BranchCode = _branchContext.CurrentBranchCode,
            AllowedBranchIds = _branchContext.AllowedBranchIds.ToList(),
            CanViewAllBranches = _branchContext.CanViewAllBranches,
            CanManageAllBranches = _branchContext.CanManageAllBranches,
            SavedAt = DateTime.Now
        });
    }

    public bool ActivateDesktop()
    {
        PersistSession();
        var layout = LoadCurrentLayout();
        layout.Settings.Enabled = true;
        layout.Settings.TemporarilyHidden = false;
        SaveLayout(layout);
        return WidgetHostProcess.TryStart();
    }

    public void DeactivateDesktop()
    {
        var layout = LoadCurrentLayout();
        layout.Settings.Enabled = false;
        SaveLayout(layout);
        WidgetHostProcess.Stop();
    }

    public bool IsHostRunning => WidgetHostProcess.IsRunning();
}
