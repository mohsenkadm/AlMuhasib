using System.Collections.ObjectModel;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Qaid.Widgets.Catalog;
using Qaid.Widgets.Config;
using Qaid.Widgets.Models;
using Qaid.Widgets.Permissions;
using Qaid.Widgets.Presentation;

namespace AlMuhasib.UI.ViewModels;

public partial class DesktopWidgetsViewModel : ViewModelBase
{
    private readonly DesktopWidgetCoordinator _coordinator;
    private readonly CurrentUserService _currentUser;
    private readonly IUserPreferencesService _preferences;
    private WidgetUserLayout _layout = new();
    private Dictionary<string, WidgetSnapshot> _cache = new(StringComparer.OrdinalIgnoreCase);
    private WidgetInstanceSettings? _draft;
    private bool _loading;

    public DesktopWidgetsViewModel(
        DesktopWidgetCoordinator coordinator,
        CurrentUserService currentUser,
        IUserPreferencesService preferences)
    {
        _coordinator = coordinator;
        _currentUser = currentUser;
        _preferences = preferences;
        PageTitle = "ودجات سطح المكتب";
        foreach (var group in WidgetCatalog.GalleryGroups)
            GalleryGroups.Add(new WidgetGalleryGroupOption(group, WidgetCatalog.GalleryGroupLabel(group)));
        AccentChoices = ["#1565C0", "#2E7D32", "#C62828", "#00796B", "#6A1B9A", "#C2410C", "#455A64"];
        WallpaperChoices = ["Bloom", "Glow", "Dusk", "Mist"];
    }

    public ObservableCollection<WidgetGalleryItem> AvailableWidgets { get; } = [];
    public ObservableCollection<WidgetGalleryItem> AddedWidgets { get; } = [];
    public ObservableCollection<WidgetGalleryItem> GalleryWidgets { get; } = [];
    public ObservableCollection<WidgetGalleryGroupOption> GalleryGroups { get; } = [];
    public ObservableCollection<WidgetLayoutTile> LayoutTiles { get; } = [];
    public ObservableCollection<WidgetFieldOption> DesignerFields { get; } = [];
    public IReadOnlyList<string> AccentChoices { get; }
    public IReadOnlyList<string> WallpaperChoices { get; }

    [ObservableProperty] private WidgetGalleryItem? _selectedWidget;
    [ObservableProperty] private WidgetGalleryGroup? _selectedGalleryGroup;
    [ObservableProperty] private string _statusText = "اختر ودجت ثم أضفها إلى سطح المكتب.";
    [ObservableProperty] private bool _hostRunning;
    [ObservableProperty] private bool _widgetsEnabled = true;
    [ObservableProperty] private bool _startWithWindows;
    [ObservableProperty] private bool _hideOnFullscreen = true;
    [ObservableProperty] private bool _pinAboveWindows;
    [ObservableProperty] private bool _useAcrylic = true;
    [ObservableProperty] private double _opacity = 0.88;
    [ObservableProperty] private int _refreshIndex;
    [ObservableProperty] private int _monitorIndex;
    [ObservableProperty] private string _previewTitle = "معاينة الودجت";
    [ObservableProperty] private string _previewValue = "—";
    [ObservableProperty] private string _previewHint = "اختر ودجت من المعرض";
    [ObservableProperty] private int _addedCount;
    [ObservableProperty] private bool _hasWidgets;
    [ObservableProperty] private bool _hasNoWidgets = true;
    [ObservableProperty] private string _desktopStatusLabel = "غير مفعّلة";
    [ObservableProperty] private string _hostRunningLabel = "بانتظار التفعيل";
    [ObservableProperty] private bool _isPreviewOpen;
    [ObservableProperty] private bool _isDesignerOpen;
    [ObservableProperty] private bool _previewDarkTheme;
    [ObservableProperty] private bool _layoutDarkTheme;
    [ObservableProperty] private string _layoutWallpaper = "Bloom";
    [ObservableProperty] private bool _temporarilyHidden;
    [ObservableProperty] private string? _selectedLayoutInstanceId;
    [ObservableProperty] private int _designerRevision;
    [ObservableProperty] private int _layoutRevision;
    [ObservableProperty] private WidgetSize _draftSize = WidgetSize.Medium;
    [ObservableProperty] private WidgetDisplayStyle _draftDisplayStyle = WidgetDisplayStyle.Fluent;
    [ObservableProperty] private string _draftAccent = "#1565C0";
    [ObservableProperty] private double _draftOpacity = 0.88;
    [ObservableProperty] private bool _draftShowTitle = true;
    [ObservableProperty] private bool _draftShowChart = true;
    [ObservableProperty] private WidgetPeriod _draftPeriod = WidgetPeriod.Today;
    [ObservableProperty] private bool _draftSupportsPeriod;
    [ObservableProperty] private bool _draftSupportsChart;
    [ObservableProperty] private string _designerTitle = "تخصيص الودجت";
    [ObservableProperty] private bool _showGallerySection = true;

    public bool AppDarkTheme => _preferences.Current.IsDarkTheme;
    public WidgetInstanceSettings? Draft => _draft;
    public IReadOnlyDictionary<string, WidgetSnapshot> Cache => _cache;
    public double LayoutSurfaceWidth { get; private set; } = 1280;
    public double LayoutSurfaceHeight { get; private set; } = 720;
    public double LayoutMonitorLeft { get; private set; }
    public double LayoutMonitorTop { get; private set; }

    public override Task InitializeAsync()
    {
        Load();
        return Task.CompletedTask;
    }

    [RelayCommand]
    private void Load()
    {
        _loading = true;
        _layout = _coordinator.LoadCurrentLayout();
        _cache = _coordinator.LoadCache();
        WidgetsEnabled = _layout.Settings.Enabled;
        StartWithWindows = _layout.Settings.StartWithWindows;
        HideOnFullscreen = _layout.Settings.HideOnFullscreen;
        PinAboveWindows = _layout.Settings.LayerMode == WidgetLayerMode.AboveWindows;
        UseAcrylic = _layout.Settings.GlassMode == WidgetGlassMode.Acrylic;
        Opacity = _layout.Settings.Opacity;
        RefreshIndex = _layout.Settings.RefreshMode switch
        {
            WidgetRefreshMode.FiveMinutes => 1,
            WidgetRefreshMode.TenMinutes => 2,
            WidgetRefreshMode.Manual => 3,
            _ => 0
        };
        MonitorIndex = _layout.Settings.MonitorIndex;
        RefreshDesktopSurface();
        var positionsChanged = NormalizeWidgetPositions();
        LayoutWallpaper = string.IsNullOrWhiteSpace(_layout.Settings.LayoutWallpaper) ? "Bloom" : _layout.Settings.LayoutWallpaper;
        TemporarilyHidden = _layout.Settings.TemporarilyHidden;
        HostRunning = _coordinator.IsHostRunning;
        HostRunningLabel = HostRunning ? "المضيف يعمل" : "المضيف متوقف";
        PreviewDarkTheme = AppDarkTheme;
        LayoutDarkTheme = AppDarkTheme;
        RebuildLists();
        DesktopStatusLabel = HostRunning ? "تعمل على سطح المكتب" : "متوقفة";
        StatusText = HostRunning ? "الودجات تعمل على سطح المكتب." : "الودجات غير مفعّلة على سطح المكتب.";
        _loading = false;
        if (positionsChanged)
            Persist();
    }

    [RelayCommand]
    private void SelectWidget(WidgetGalleryItem? item)
    {
        if (item is null) return;
        SelectedWidget = item;
        PreviewTitle = item.Title;
        PreviewValue = item.PreviewValue;
        PreviewHint = item.Description;
        IsPreviewOpen = true;
    }

    [RelayCommand]
    private void ClosePreview() => IsPreviewOpen = false;

    [RelayCommand]
    private void OpenDesigner(WidgetGalleryItem? item)
    {
        item ??= SelectedWidget;
        if (item is null) return;
        SelectedWidget = item;
        var existing = _layout.Widgets.FirstOrDefault(w => w.WidgetId == item.Id);
        _draft = existing?.Clone() ?? WidgetConfigStore.CreateInstance(item.Id, _layout.Widgets.Count, 40, 40);
        var def = WidgetCatalog.Find(item.Id);
        DraftSize = _draft.Size;
        DraftDisplayStyle = _draft.DisplayStyle;
        DraftAccent = _draft.AccentOverride ?? def?.Accent ?? "#1565C0";
        DraftOpacity = _draft.Opacity;
        DraftShowTitle = _draft.ShowTitle;
        DraftShowChart = _draft.ShowChart;
        DraftPeriod = _draft.Period;
        DraftSupportsPeriod = def?.SupportsPeriod == true;
        DraftSupportsChart = def?.ChartKind != WidgetChartKind.None;
        DesignerTitle = $"تخصيص · {item.Title}";
        RebuildDesignerFields();
        IsPreviewOpen = false;
        IsDesignerOpen = true;
        DesignerRevision++;
    }

    [RelayCommand]
    private void SaveDesigner()
    {
        if (_draft is null || SelectedWidget is null)
            return;

        ApplyDraftFromUi();
        var existing = _layout.Widgets.FirstOrDefault(w => w.WidgetId == SelectedWidget.Id);
        if (existing is null)
        {
            var point = NextDesktopPoint();
            _draft.X = point.X;
            _draft.Y = point.Y;
            _draft.Order = _layout.Widgets.Count;
            _layout.Widgets.Add(_draft.Clone());
            StatusText = $"تمت إضافة {SelectedWidget.Title}.";
        }
        else
        {
            existing.CopyDesignFrom(_draft);
            StatusText = $"تم حفظ تخصيص {SelectedWidget.Title}.";
        }

        Persist();
        RebuildLists();
        IsDesignerOpen = false;
        _draft = null;
    }

    [RelayCommand]
    private void CancelDesigner()
    {
        IsDesignerOpen = false;
        _draft = null;
    }

    [RelayCommand]
    private void SelectGalleryGroup(WidgetGalleryGroupOption? option)
    {
        SelectedGalleryGroup = option?.Group;
        RebuildLists();
    }

    [RelayCommand]
    private void ShowAllGalleryGroups()
    {
        SelectedGalleryGroup = null;
        RebuildLists();
    }

    [RelayCommand]
    private void AddWidget(WidgetGalleryItem? item)
    {
        item ??= SelectedWidget;
        if (item is null) return;
        if (_layout.Widgets.Any(w => w.WidgetId == item.Id))
        {
            StatusText = "هذه الودجت مضافة مسبقاً.";
            return;
        }

        var point = WidgetMetrics.IsShortcut(item.Id) ? NextShortcutPoint() : NextDesktopPoint();
        _layout.Widgets.Add(WidgetConfigStore.CreateInstance(item.Id, _layout.Widgets.Count, point.X, point.Y));
        Persist();
        RebuildLists();
        StatusText = $"تمت إضافة {item.Title}.";
        IsPreviewOpen = false;
    }

    [RelayCommand]
    private void RemoveWidget(WidgetGalleryItem? item)
    {
        item ??= SelectedWidget;
        if (item is null) return;
        _layout.Widgets.RemoveAll(w => w.WidgetId == item.Id);
        Persist();
        RebuildLists();
        StatusText = $"تمت إزالة {item.Title}.";
        IsPreviewOpen = false;
    }

    [RelayCommand]
    private void ToggleWidget(WidgetGalleryItem? item)
    {
        if (item is null) return;
        var instance = _layout.Widgets.FirstOrDefault(w => w.WidgetId == item.Id);
        if (instance is null) return;
        instance.Enabled = !instance.Enabled;
        Persist();
        RebuildLists();
    }

    [RelayCommand]
    private void HideWidget(WidgetGalleryItem? item)
    {
        if (item is null) return;
        var instance = _layout.Widgets.FirstOrDefault(w => w.WidgetId == item.Id);
        if (instance is null) return;
        instance.Hidden = !instance.Hidden;
        Persist();
        RebuildLists();
    }

    [RelayCommand]
    private void CycleSize(WidgetGalleryItem? item)
    {
        if (item is null) return;
        var instance = _layout.Widgets.FirstOrDefault(w => w.WidgetId == item.Id);
        var def = WidgetCatalog.Find(item.Id);
        if (instance is null || def is null) return;
        var sizes = def.AllowedSizes.ToList();
        var index = sizes.IndexOf(instance.Size);
        instance.Size = sizes[(index + 1) % sizes.Count];
        instance.CustomWidth = 0;
        instance.CustomHeight = 0;
        Persist();
        RebuildLists();
    }

    [RelayCommand]
    private void MoveUp(WidgetGalleryItem? item)
    {
        if (item is null) return;
        var ordered = _layout.Widgets.OrderBy(w => w.Order).ToList();
        var index = ordered.FindIndex(w => w.WidgetId == item.Id);
        if (index <= 0) return;
        (ordered[index - 1].Order, ordered[index].Order) = (ordered[index].Order, ordered[index - 1].Order);
        Persist();
        RebuildLists();
    }

    [RelayCommand]
    private void MoveDown(WidgetGalleryItem? item)
    {
        if (item is null) return;
        var ordered = _layout.Widgets.OrderBy(w => w.Order).ToList();
        var index = ordered.FindIndex(w => w.WidgetId == item.Id);
        if (index < 0 || index >= ordered.Count - 1) return;
        (ordered[index + 1].Order, ordered[index].Order) = (ordered[index].Order, ordered[index + 1].Order);
        Persist();
        RebuildLists();
    }

    public void Reorder(string sourceId, string targetId)
    {
        var ordered = _layout.Widgets.OrderBy(w => w.Order).ToList();
        var source = ordered.FirstOrDefault(w => w.WidgetId == sourceId);
        var target = ordered.FirstOrDefault(w => w.WidgetId == targetId);
        if (source is null || target is null || source == target) return;
        ordered.Remove(source);
        ordered.Insert(ordered.IndexOf(target), source);
        for (var i = 0; i < ordered.Count; i++)
            ordered[i].Order = i;
        Persist();
        RebuildLists();
    }

    [RelayCommand]
    private void ResetLayout()
    {
        TileLayout();
        Persist();
        RebuildLists();
        StatusText = "تمت إعادة الترتيب الافتراضي.";
    }

    [RelayCommand]
    private void SaveAndActivate()
    {
        ApplySettingsToLayout();
        Persist();
        if (!_coordinator.ActivateDesktop())
        {
            StatusText = "تعذر تشغيل مضيف الودجات. تأكد من وجود Qaid.WidgetHost.exe بجانب البرنامج.";
            HostRunning = false;
            DesktopStatusLabel = "تعذر التشغيل";
            return;
        }

        HostRunning = true;
        DesktopStatusLabel = "تعمل على سطح المكتب";
        StatusText = "تم الحفظ وتفعيل الودجات على سطح المكتب.";
    }

    [RelayCommand]
    private void StopDesktop()
    {
        ApplySettingsToLayout();
        _coordinator.DeactivateDesktop();
        HostRunning = false;
        DesktopStatusLabel = "متوقفة";
        StatusText = "تم إيقاف ودجات سطح المكتب.";
    }

    [RelayCommand]
    private void RestoreDefaults()
    {
        _layout.Settings = WidgetGlobalSettings.CreateDefault();
        Persist();
        Load();
        StatusText = "تمت استعادة الإعدادات الافتراضية.";
    }

    [RelayCommand]
    private void PreviewDesktop()
    {
        SaveAndActivate();
        StatusText = HostRunning
            ? "المعاينة تعمل الآن على سطح المكتب بالبيانات الحقيقية."
            : StatusText;
    }

    [RelayCommand]
    private void ToggleAllWidgetsVisibility()
    {
        _layout.Settings.TemporarilyHidden = !_layout.Settings.TemporarilyHidden;
        TemporarilyHidden = _layout.Settings.TemporarilyHidden;
        Persist();
        StatusText = TemporarilyHidden ? "أُخفيت جميع الودجات مؤقتاً." : "أُظهرت جميع الودجات.";
    }

    [RelayCommand]
    private void CycleWallpaper()
    {
        var index = WallpaperChoices.ToList().IndexOf(LayoutWallpaper);
        LayoutWallpaper = WallpaperChoices[(index + 1) % WallpaperChoices.Count];
        _layout.Settings.LayoutWallpaper = LayoutWallpaper;
        Persist();
        LayoutRevision++;
    }

    [RelayCommand]
    private void ToggleLayoutTheme() => LayoutDarkTheme = !LayoutDarkTheme;

    [RelayCommand]
    private void TogglePreviewTheme()
    {
        PreviewDarkTheme = !PreviewDarkTheme;
        DesignerRevision++;
    }

    [RelayCommand]
    private void ToggleGallerySection() => ShowGallerySection = !ShowGallerySection;

    [RelayCommand]
    private void BringForward()
    {
        var item = SelectedInstance();
        if (item is null) return;
        var ordered = _layout.Widgets.OrderBy(w => w.Order).ToList();
        var index = ordered.IndexOf(item);
        if (index < 0 || index >= ordered.Count - 1) return;
        (ordered[index + 1].Order, ordered[index].Order) = (ordered[index].Order, ordered[index + 1].Order);
        Persist();
        RebuildLists();
    }

    [RelayCommand]
    private void SendBack()
    {
        var item = SelectedInstance();
        if (item is null) return;
        var ordered = _layout.Widgets.OrderBy(w => w.Order).ToList();
        var index = ordered.IndexOf(item);
        if (index <= 0) return;
        (ordered[index - 1].Order, ordered[index].Order) = (ordered[index].Order, ordered[index - 1].Order);
        Persist();
        RebuildLists();
    }

    [RelayCommand]
    private void SetDraftSize(string? size)
    {
        DraftSize = size switch
        {
            "Small" => WidgetSize.Small,
            "Large" => WidgetSize.Large,
            _ => WidgetSize.Medium
        };
    }

    [RelayCommand]
    private void SetDraftStyle(string? style)
    {
        DraftDisplayStyle = style switch
        {
            "Compact" => WidgetDisplayStyle.Compact,
            "Emphasis" => WidgetDisplayStyle.Emphasis,
            _ => WidgetDisplayStyle.Fluent
        };
    }

    [RelayCommand]
    private void SetDraftAccent(string? accent)
    {
        if (!string.IsNullOrWhiteSpace(accent))
            DraftAccent = accent;
    }

    [RelayCommand]
    private void SetDraftPeriod(string? period)
    {
        DraftPeriod = period switch
        {
            "Yesterday" => WidgetPeriod.Yesterday,
            "Last7Days" => WidgetPeriod.Last7Days,
            "Last30Days" => WidgetPeriod.Last30Days,
            _ => WidgetPeriod.Today
        };
    }

    [RelayCommand]
    private void OpenDesignerForSelectedLayout()
    {
        var instance = SelectedInstance();
        if (instance is null) return;
        var item = AddedWidgets.FirstOrDefault(w => w.Id == instance.WidgetId)
                   ?? GalleryWidgets.FirstOrDefault(w => w.Id == instance.WidgetId);
        OpenDesigner(item);
    }

    [RelayCommand]
    private void HideSelectedLayout()
    {
        var instance = SelectedInstance();
        if (instance is null) return;
        HideWidget(AddedWidgets.FirstOrDefault(w => w.Id == instance.WidgetId));
    }

    [RelayCommand]
    private void RemoveSelectedLayout()
    {
        var instance = SelectedInstance();
        if (instance is null) return;
        RemoveWidget(AddedWidgets.FirstOrDefault(w => w.Id == instance.WidgetId));
        SelectedLayoutInstanceId = null;
    }

    [RelayCommand]
    private void SaveLayoutChanges()
    {
        ApplySettingsToLayout();
        NormalizeWidgetPositions();
        Persist();
        if (WidgetsEnabled)
        {
            if (!_coordinator.ActivateDesktop())
            {
                StatusText = "حُفظ التخطيط، وتعذر تشغيل مضيف الودجات لتطبيقه على ويندوز.";
                HostRunning = false;
                return;
            }

            HostRunning = true;
            DesktopStatusLabel = "تعمل على سطح المكتب";
            StatusText = "تم حفظ التخطيط وتطبيقه على سطح المكتب بنفس المواضع والقياسات.";
            return;
        }

        StatusText = "تم حفظ تخطيط سطح المكتب.";
    }

    public WidgetSnapshot ResolveSnapshot(string widgetId)
    {
        var def = WidgetCatalog.Find(widgetId);
        if (def is null)
            return new WidgetSnapshot { WidgetId = widgetId, Title = widgetId, PrimaryText = "—" };
        return WidgetPreviewFactory.Resolve(def, _cache);
    }

    public WidgetInstanceSettings? FindInstance(string instanceId) =>
        _layout.Widgets.FirstOrDefault(w => w.InstanceId == instanceId);

    public WidgetInstanceSettings? FindInstanceByWidget(string widgetId) =>
        _layout.Widgets.FirstOrDefault(w => w.WidgetId == widgetId);

    public void RefreshDesignerPreview() => RefreshDraft();

    public void SelectLayoutTile(string? instanceId) => SelectedLayoutInstanceId = instanceId;

    public void MoveLayoutTile(string instanceId, double x, double y)
    {
        var item = FindInstance(instanceId);
        if (item is null) return;
        var size = WidgetMetrics.GetSize(item);
        var clamped = WidgetLayoutMath.ClampToCanvas(x, y, size.Width, size.Height, LayoutSurfaceWidth, LayoutSurfaceHeight);
        item.X = LayoutMonitorLeft + clamped.X;
        item.Y = LayoutMonitorTop + clamped.Y;
        Persist();
        RebuildLists();
    }

    public void ResizeLayoutTile(string instanceId, double width, double height)
    {
        var item = FindInstance(instanceId);
        var def = item is null ? null : WidgetCatalog.Find(item.WidgetId);
        if (item is null || def is null) return;
        if (def.Kind == WidgetKind.Shortcuts)
            return;
        item.CustomWidth = Math.Clamp(width, 160, Math.Max(160, LayoutSurfaceWidth));
        item.CustomHeight = Math.Clamp(height, 110, Math.Max(110, LayoutSurfaceHeight));
        var nearest = WidgetMetrics.NearestSize(item.CustomWidth, item.CustomHeight, def.Kind);
        if (def.AllowedSizes.Contains(nearest))
            item.Size = nearest;
        Persist();
        RebuildLists();
    }

    public IReadOnlyList<WidgetRect> CurrentRects(string? exceptId = null) =>
        LayoutTiles.Where(t => t.InstanceId != exceptId)
            .Select(t => new WidgetRect(t.InstanceId, t.X, t.Y, t.Width, t.Height))
            .ToList();

    partial void OnWidgetsEnabledChanged(bool value) => PersistSettingsOnly();
    partial void OnStartWithWindowsChanged(bool value) => PersistSettingsOnly();
    partial void OnHideOnFullscreenChanged(bool value) => PersistSettingsOnly();
    partial void OnPinAboveWindowsChanged(bool value) => PersistSettingsOnly();
    partial void OnUseAcrylicChanged(bool value) => PersistSettingsOnly();
    partial void OnOpacityChanged(double value) => PersistSettingsOnly();
    partial void OnRefreshIndexChanged(int value) => PersistSettingsOnly();
    partial void OnMonitorIndexChanged(int value)
    {
        RefreshDesktopSurface();
        PersistSettingsOnly();
        RebuildLists();
    }
    partial void OnDraftSizeChanged(WidgetSize value) => RefreshDraft();
    partial void OnDraftDisplayStyleChanged(WidgetDisplayStyle value) => RefreshDraft();
    partial void OnDraftAccentChanged(string value) => RefreshDraft();
    partial void OnDraftOpacityChanged(double value) => RefreshDraft();
    partial void OnDraftShowTitleChanged(bool value) => RefreshDraft();
    partial void OnDraftShowChartChanged(bool value) => RefreshDraft();
    partial void OnDraftPeriodChanged(WidgetPeriod value) => RefreshDraft();

    private void RefreshDraft()
    {
        if (_draft is null || !IsDesignerOpen)
            return;
        ApplyDraftFromUi();
        DesignerRevision++;
    }

    private void ApplyDraftFromUi()
    {
        if (_draft is null) return;
        var def = WidgetCatalog.Find(_draft.WidgetId);
        _draft.Size = def is not null && def.AllowedSizes.Contains(DraftSize) ? DraftSize : def?.DefaultSize ?? DraftSize;
        _draft.DisplayStyle = DraftDisplayStyle;
        _draft.AccentOverride = DraftAccent;
        _draft.Opacity = DraftOpacity;
        _draft.ShowTitle = DraftShowTitle;
        _draft.ShowChart = DraftShowChart;
        _draft.Period = DraftPeriod;
        _draft.CustomWidth = 0;
        _draft.CustomHeight = 0;
        _draft.HiddenFields = DesignerFields.Where(f => !f.IsVisible).Select(f => f.Title).ToList();
    }

    public void ToggleDesignerField(WidgetFieldOption field)
    {
        field.IsVisible = !field.IsVisible;
        RefreshDraft();
    }

    private void PersistSettingsOnly()
    {
        if (_loading)
            return;
        if (_layout.UserId == 0 && _currentUser.UserId is null)
            return;
        ApplySettingsToLayout();
        Persist();
    }

    private void ApplySettingsToLayout()
    {
        _layout.Settings.Enabled = WidgetsEnabled;
        _layout.Settings.StartWithWindows = StartWithWindows;
        _layout.Settings.HideOnFullscreen = HideOnFullscreen;
        _layout.Settings.LayerMode = PinAboveWindows ? WidgetLayerMode.AboveWindows : WidgetLayerMode.BehindWindows;
        _layout.Settings.GlassMode = UseAcrylic ? WidgetGlassMode.Acrylic : WidgetGlassMode.Transparent;
        _layout.Settings.Opacity = Opacity;
        _layout.Settings.MonitorIndex = Math.Max(0, MonitorIndex);
        _layout.Settings.LayoutWallpaper = LayoutWallpaper;
        _layout.Settings.TemporarilyHidden = TemporarilyHidden;
        _layout.Settings.RefreshMode = RefreshIndex switch
        {
            1 => WidgetRefreshMode.FiveMinutes,
            2 => WidgetRefreshMode.TenMinutes,
            3 => WidgetRefreshMode.Manual,
            _ => WidgetRefreshMode.TwoMinutes
        };
        foreach (var widget in _layout.Widgets)
            widget.Opacity = Opacity;
    }

    private void Persist()
    {
        _coordinator.SaveLayout(_layout);
        HostRunning = _coordinator.IsHostRunning;
        DesktopStatusLabel = HostRunning ? "تعمل على سطح المكتب" : "متوقفة";
        AddedCount = _layout.Widgets.Count;
        HasWidgets = AddedCount > 0;
        HasNoWidgets = AddedCount == 0;
        HostRunningLabel = HostRunning ? "المضيف يعمل" : "المضيف متوقف";
    }

    private void RebuildLists()
    {
        var gate = new WidgetPermissionGate(_currentUser.Role, BuildPermissionSnapshot());
        AvailableWidgets.Clear();
        AddedWidgets.Clear();
        GalleryWidgets.Clear();
        LayoutTiles.Clear();

        foreach (var def in gate.FilterCatalog())
        {
            var instance = _layout.Widgets.FirstOrDefault(w => w.WidgetId == def.Id);
            var item = WidgetGalleryItem.From(def, instance, ResolveSnapshot(def.Id));
            if (instance is null)
                AvailableWidgets.Add(item);
            else
            {
                AddedWidgets.Add(item);
                var (width, height) = WidgetMetrics.GetSize(instance);
                LayoutTiles.Add(new WidgetLayoutTile
                {
                    InstanceId = instance.InstanceId,
                    WidgetId = instance.WidgetId,
                    Title = def.Title,
                    X = ToCanvasX(instance.X),
                    Y = ToCanvasY(instance.Y),
                    Width = width,
                    Height = height,
                    Order = instance.Order,
                    Hidden = instance.Hidden
                });
            }

            if (WidgetCatalog.MatchesGalleryGroup(def, SelectedGalleryGroup))
                GalleryWidgets.Add(item);
        }

        AddedCount = AddedWidgets.Count;
        HasWidgets = AddedCount > 0;
        HasNoWidgets = AddedCount == 0;
        RefreshDesktopSurface();
        LayoutRevision++;
        DesignerRevision++;
    }

    private void RebuildDesignerFields()
    {
        DesignerFields.Clear();
        if (_draft is null) return;
        var snapshot = ResolveSnapshot(_draft.WidgetId);
        foreach (var item in snapshot.Items)
        {
            DesignerFields.Add(new WidgetFieldOption
            {
                Title = item.Title,
                IsVisible = !_draft.HiddenFields.Contains(item.Title, StringComparer.OrdinalIgnoreCase)
            });
        }
    }

    private void RefreshDesktopSurface()
    {
        var area = WidgetDesktopBounds.GetWorkArea(MonitorIndex);
        LayoutMonitorLeft = area.Left;
        LayoutMonitorTop = area.Top;
        LayoutSurfaceWidth = area.Width;
        LayoutSurfaceHeight = area.Height;
    }

    private double ToCanvasX(double screenX) => screenX - LayoutMonitorLeft;
    private double ToCanvasY(double screenY) => screenY - LayoutMonitorTop;

    private bool NormalizeWidgetPositions()
    {
        RefreshDesktopSurface();
        var changed = false;
        foreach (var widget in _layout.Widgets)
        {
            var originalX = widget.X;
            var originalY = widget.Y;
            if (widget.X < LayoutMonitorLeft - 1)
                widget.X += LayoutMonitorLeft;
            if (widget.Y < LayoutMonitorTop - 1)
                widget.Y += LayoutMonitorTop;

            var (width, height) = WidgetMetrics.GetSize(widget);
            var clamped = WidgetLayoutMath.ClampToCanvas(
                widget.X - LayoutMonitorLeft,
                widget.Y - LayoutMonitorTop,
                width,
                height,
                LayoutSurfaceWidth,
                LayoutSurfaceHeight);
            widget.X = LayoutMonitorLeft + clamped.X;
            widget.Y = LayoutMonitorTop + clamped.Y;
            if (Math.Abs(widget.X - originalX) > 0.5 || Math.Abs(widget.Y - originalY) > 0.5)
                changed = true;
        }

        return changed;
    }

    private (double X, double Y) NextDesktopPoint()
    {
        RefreshDesktopSurface();
        var offset = 36 + _layout.Widgets.Count * 28;
        return (LayoutMonitorLeft + offset, LayoutMonitorTop + offset);
    }

    private (double X, double Y) NextShortcutPoint()
    {
        RefreshDesktopSurface();
        var (width, height) = WidgetMetrics.GetSize(new WidgetInstanceSettings { WidgetId = WidgetIds.ShortcutPos, Size = WidgetSize.Small });
        var right = LayoutSurfaceWidth - 24 - width;
        for (var row = 0; row < 8; row++)
        {
            for (var col = 0; col < 14; col++)
            {
                var x = right - col * WidgetMetrics.IconCellWidth;
                var y = 56 + row * WidgetMetrics.IconCellHeight;
                if (x < 16 || y + height > LayoutSurfaceHeight - 16)
                    continue;

                var candidate = new WidgetRect("new", x, y, width, height);
                var overlaps = _layout.Widgets.Any(widget =>
                {
                    var size = WidgetMetrics.GetSize(widget);
                    var other = new WidgetRect(widget.InstanceId, ToCanvasX(widget.X), ToCanvasY(widget.Y), size.Width, size.Height);
                    return WidgetLayoutMath.Overlaps(candidate, other, 4);
                });
                if (!overlaps)
                    return (LayoutMonitorLeft + x, LayoutMonitorTop + y);
            }
        }

        return NextDesktopPoint();
    }

    private void TileLayout()
    {
        RefreshDesktopSurface();
        var x = 24d;
        var y = 24d;
        var rowHeight = 0d;
        foreach (var widget in _layout.Widgets.OrderBy(w => w.Order))
        {
            widget.Hidden = false;
            widget.Enabled = true;
            widget.CustomWidth = 0;
            widget.CustomHeight = 0;
            var (width, height) = WidgetMetrics.GetSize(widget);
            if (x + width > LayoutSurfaceWidth - 24)
            {
                x = 24;
                y += rowHeight + 16;
                rowHeight = 0;
            }
            widget.X = LayoutMonitorLeft + x;
            widget.Y = LayoutMonitorTop + y;
            x += width + 16;
            rowHeight = Math.Max(rowHeight, height);
        }
    }

    private WidgetInstanceSettings? SelectedInstance() =>
        string.IsNullOrWhiteSpace(SelectedLayoutInstanceId) ? null : FindInstance(SelectedLayoutInstanceId);

    private IEnumerable<AlMuhasib.Core.Entities.Permission> BuildPermissionSnapshot()
    {
        var screens = WidgetCatalog.All.SelectMany(w => w.RequiredScreens).Distinct();
        foreach (var screen in screens)
        {
            yield return new AlMuhasib.Core.Entities.Permission
            {
                ScreenName = screen,
                CanView = _currentUser.IsAdmin || _currentUser.CanView(screen) || string.Equals(screen, "Dashboard", StringComparison.OrdinalIgnoreCase)
            };
        }
    }
}

public sealed class WidgetGalleryGroupOption
{
    public WidgetGalleryGroupOption(WidgetGalleryGroup group, string label)
    {
        Group = group;
        Label = label;
    }

    public WidgetGalleryGroup Group { get; }
    public string Label { get; }
}

public sealed class WidgetFieldOption : ObservableObject
{
    private bool _isVisible = true;
    public string Title { get; init; } = string.Empty;
    public bool IsVisible
    {
        get => _isVisible;
        set => SetProperty(ref _isVisible, value);
    }
}

public sealed class WidgetLayoutTile
{
    public string InstanceId { get; init; } = string.Empty;
    public string WidgetId { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public int Order { get; init; }
    public bool Hidden { get; init; }
}

public sealed class WidgetGalleryItem
{
    public string Id { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
    public string PreviewValue { get; init; } = string.Empty;
    public string Accent { get; init; } = "#1565C0";
    public bool IsAdded { get; init; }
    public bool IsEnabled { get; init; }
    public bool IsHidden { get; init; }
    public string SizeLabel { get; init; } = "متوسط";
    public bool UsesLiveData { get; init; }
    public string DataSourceLabel => UsesLiveData ? "أرقام حقيقية من قيد" : "معاينة تصميم";
    public string StatusLabel => !IsAdded ? "متاحة" : IsHidden ? "مخفية" : IsEnabled ? "مفعّلة" : "معطّلة";
    public string ActionLabel => IsAdded ? "مضافة" : "إضافة";

    public static WidgetGalleryItem From(WidgetDefinition def, WidgetInstanceSettings? instance, WidgetSnapshot? snapshot = null) => new()
    {
        Id = def.Id,
        Title = def.Title,
        Description = def.Description,
        Category = WidgetCatalog.GalleryGroupLabel(def.GalleryGroup),
        PreviewValue = snapshot?.PrimaryText ?? def.PreviewValue,
        Accent = def.Accent,
        IsAdded = instance is not null,
        IsEnabled = instance?.Enabled ?? false,
        IsHidden = instance?.Hidden ?? false,
        UsesLiveData = snapshot is not null && !WidgetPreviewFactory.IsDesignPreview(snapshot),
        SizeLabel = WidgetMetrics.SizeLabel(instance?.Size ?? def.DefaultSize)
    };
}
