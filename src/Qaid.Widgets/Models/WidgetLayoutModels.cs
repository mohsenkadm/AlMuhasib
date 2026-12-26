namespace Qaid.Widgets.Models;

public sealed class WidgetGlobalSettings
{
    public bool Enabled { get; set; } = true;
    public bool StartWithWindows { get; set; }
    public WidgetGlassMode GlassMode { get; set; } = WidgetGlassMode.Acrylic;
    public double Opacity { get; set; } = 0.88;
    public WidgetRefreshMode RefreshMode { get; set; } = WidgetRefreshMode.TwoMinutes;
    public int MonitorIndex { get; set; }
    public bool HideOnFullscreen { get; set; } = true;
    public WidgetLayerMode LayerMode { get; set; } = WidgetLayerMode.BehindWindows;
    public bool UseDarkTheme { get; set; }
    public bool TemporarilyHidden { get; set; }
    public string LayoutWallpaper { get; set; } = "Bloom";

    public int RefreshIntervalSeconds => RefreshMode switch
    {
        WidgetRefreshMode.FiveMinutes => 300,
        WidgetRefreshMode.TenMinutes => 600,
        WidgetRefreshMode.Manual => 0,
        _ => 120
    };

    public static WidgetGlobalSettings CreateDefault() => new();
}

public sealed class WidgetInstanceSettings
{
    public string InstanceId { get; set; } = Guid.NewGuid().ToString("N");
    public string WidgetId { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public bool Hidden { get; set; }
    public WidgetSize Size { get; set; } = WidgetSize.Medium;
    public double X { get; set; } = 40;
    public double Y { get; set; } = 40;
    public int Order { get; set; }
    public string? AccentOverride { get; set; }
    public double Opacity { get; set; } = 0.88;
    public bool ShowTitle { get; set; } = true;
    public bool ShowChart { get; set; } = true;
    public WidgetDisplayStyle DisplayStyle { get; set; } = WidgetDisplayStyle.Fluent;
    public WidgetPeriod Period { get; set; } = WidgetPeriod.Today;
    public double CustomWidth { get; set; }
    public double CustomHeight { get; set; }
    public List<string> HiddenFields { get; set; } = [];

    public WidgetInstanceSettings Clone() => new()
    {
        InstanceId = InstanceId,
        WidgetId = WidgetId,
        Enabled = Enabled,
        Hidden = Hidden,
        Size = Size,
        X = X,
        Y = Y,
        Order = Order,
        AccentOverride = AccentOverride,
        Opacity = Opacity,
        ShowTitle = ShowTitle,
        ShowChart = ShowChart,
        DisplayStyle = DisplayStyle,
        Period = Period,
        CustomWidth = CustomWidth,
        CustomHeight = CustomHeight,
        HiddenFields = [.. HiddenFields]
    };

    public void CopyDesignFrom(WidgetInstanceSettings source)
    {
        Size = source.Size;
        AccentOverride = source.AccentOverride;
        Opacity = source.Opacity;
        ShowTitle = source.ShowTitle;
        ShowChart = source.ShowChart;
        DisplayStyle = source.DisplayStyle;
        Period = source.Period;
        CustomWidth = source.CustomWidth;
        CustomHeight = source.CustomHeight;
        HiddenFields = [.. source.HiddenFields];
    }
}

public sealed class WidgetUserLayout
{
    public int UserId { get; set; }
    public string Username { get; set; } = string.Empty;
    public WidgetGlobalSettings Settings { get; set; } = WidgetGlobalSettings.CreateDefault();
    public List<WidgetInstanceSettings> Widgets { get; set; } = [];
}

public sealed class WidgetSessionInfo
{
    public int UserId { get; set; }
    public string Username { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Role { get; set; } = "User";
    public int? BranchId { get; set; }
    public string? BranchName { get; set; }
    public string? BranchCode { get; set; }
    public List<int> AllowedBranchIds { get; set; } = [];
    public bool CanViewAllBranches { get; set; }
    public bool CanManageAllBranches { get; set; }
    public DateTime SavedAt { get; set; } = DateTime.Now;
}
