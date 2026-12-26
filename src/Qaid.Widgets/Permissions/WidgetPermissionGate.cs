using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using Qaid.Widgets.Catalog;
using Qaid.Widgets.Models;

namespace Qaid.Widgets.Permissions;

public sealed class WidgetPermissionGate
{
    private readonly HashSet<string> _viewable;
    private readonly bool _isAdmin;

    public WidgetPermissionGate(UserRole role, IEnumerable<Permission> permissions)
    {
        _isAdmin = role == UserRole.Admin;
        _viewable = permissions
            .Where(p => p.CanView)
            .Select(p => p.ScreenName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public bool CanAccess(WidgetDefinition definition)
    {
        if (definition.RequiredScreens.Count == 0)
            return true;

        if (_isAdmin && _viewable.Count == 0)
            return true;

        if (definition.RequiredScreens.Any(s => string.Equals(s, "Dashboard", StringComparison.OrdinalIgnoreCase)))
        {
            if (definition.RequiredScreens.Count == 1)
                return true;
        }

        return definition.RequiredScreens.Any(CanView);
    }

    public bool CanView(string screenName)
    {
        if (string.Equals(screenName, "Dashboard", StringComparison.OrdinalIgnoreCase))
            return true;
        if (_isAdmin && _viewable.Count == 0)
            return true;
        return _viewable.Contains(screenName);
    }

    public IEnumerable<WidgetDefinition> FilterCatalog() =>
        WidgetCatalog.All.Where(CanAccess);
}
