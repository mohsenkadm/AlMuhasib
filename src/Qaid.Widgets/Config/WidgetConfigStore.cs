using Qaid.Widgets.Catalog;
using Qaid.Widgets.Models;

namespace Qaid.Widgets.Config;

public sealed class WidgetConfigStore
{
    public WidgetUserLayout LoadOrCreate(int userId, string username)
    {
        var path = WidgetPaths.LayoutFile(userId);
        var layout = JsonFileStore.Read<WidgetUserLayout>(path);
        if (layout is null)
        {
            layout = new WidgetUserLayout
            {
                UserId = userId,
                Username = username
            };
            Save(layout);
        }

        layout.UserId = userId;
        if (string.IsNullOrWhiteSpace(layout.Username))
            layout.Username = username;
        layout.Settings ??= WidgetGlobalSettings.CreateDefault();
        layout.Widgets ??= [];
        Normalize(layout);
        return layout;
    }

    public void Save(WidgetUserLayout layout)
    {
        Normalize(layout);
        JsonFileStore.Write(WidgetPaths.LayoutFile(layout.UserId), layout);
    }

    public WidgetSessionInfo? LoadSession() => JsonFileStore.Read<WidgetSessionInfo>(WidgetPaths.SessionFile);

    public void SaveSession(WidgetSessionInfo session) => JsonFileStore.Write(WidgetPaths.SessionFile, session);

    public Dictionary<string, WidgetSnapshot> LoadCache(int userId) =>
        JsonFileStore.Read<Dictionary<string, WidgetSnapshot>>(WidgetPaths.CacheFile(userId))
        ?? new Dictionary<string, WidgetSnapshot>(StringComparer.OrdinalIgnoreCase);

    public void SaveCache(int userId, Dictionary<string, WidgetSnapshot> cache) =>
        JsonFileStore.Write(WidgetPaths.CacheFile(userId), cache);

    public static void Normalize(WidgetUserLayout layout)
    {
        layout.Settings.Opacity = Math.Clamp(layout.Settings.Opacity, 0.55, 1.0);
        var order = 0;
        foreach (var widget in layout.Widgets.OrderBy(w => w.Order).ThenBy(w => w.InstanceId).ToList())
        {
            widget.Order = order++;
            widget.Opacity = Math.Clamp(widget.Opacity <= 0 ? layout.Settings.Opacity : widget.Opacity, 0.55, 1.0);
            widget.HiddenFields ??= [];
            if (widget.CustomWidth < 0) widget.CustomWidth = 0;
            if (widget.CustomHeight < 0) widget.CustomHeight = 0;
            var def = WidgetCatalog.Find(widget.WidgetId);
            if (def is null)
                continue;
            if (def.Kind == WidgetKind.Shortcuts)
            {
                widget.CustomWidth = 0;
                widget.CustomHeight = 0;
            }
            if (!def.AllowedSizes.Contains(widget.Size))
                widget.Size = def.DefaultSize;
        }
    }

    public static WidgetInstanceSettings CreateInstance(string widgetId, int order, double x, double y)
    {
        var def = WidgetCatalog.Find(widgetId) ?? throw new InvalidOperationException("ودجت غير معروفة.");
        return new WidgetInstanceSettings
        {
            WidgetId = widgetId,
            Size = def.DefaultSize,
            Order = order,
            X = x,
            Y = y,
            Opacity = 0.88,
            ShowTitle = true,
            ShowChart = true,
            DisplayStyle = WidgetDisplayStyle.Fluent,
            Period = WidgetPeriod.Today
        };
    }
}
