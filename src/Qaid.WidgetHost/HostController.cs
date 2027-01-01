using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Threading;
using Qaid.Widgets.Catalog;
using Qaid.Widgets.Config;
using Qaid.Widgets.Data;
using Qaid.Widgets.Hosting;
using Qaid.Widgets.Ipc;
using Qaid.Widgets.Models;
using Qaid.Widgets.Presentation;
using Qaid.Widgets.Runtime;
using Qaid.WidgetHost.Native;

namespace Qaid.WidgetHost;

public sealed class HostController : IDisposable
{             
    private readonly WidgetConfigStore _store = new();
    private readonly Dictionary<string, WidgetWindow> _windows = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, WidgetSnapshot> _snapshots = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _refreshTimer = new();
    private readonly DispatcherTimer _watchTimer = new();
    private FileSystemWatcher? _watcher;
    private NotifyIcon? _tray;
    private WidgetRuntime? _runtime;
    private WidgetUserLayout? _layout;
    private DateTime _layoutStamp;
    private DateTime _sessionStamp;
    private bool _busy;

    public void Start()
    {
        CreateTray();
        WatchFiles();
        _refreshTimer.Tick += async (_, _) => await RefreshAllAsync(false);
        _watchTimer.Interval = TimeSpan.FromSeconds(2);
        _watchTimer.Tick += async (_, _) => await OnWatchTickAsync();
        _watchTimer.Start();
        _ = ReloadAsync();
    }

    public async Task RefreshWidgetAsync(string widgetId, bool force)
    {
        if (_runtime is null)
            return;
        try
        {
            var snap = await _runtime.Data.GetAsync(widgetId, _runtime.Permissions, force);
            _snapshots[widgetId] = snap;
            foreach (var window in _windows.Values.Where(w => w.WidgetId == widgetId))
            {
                window.Bind(snap);
                window.Pulse();
            }
            PersistCache();
        }
        catch (Exception ex)
        {
            Log(ex);
            ApplyStale(widgetId);
        }
    }

    public void SavePosition(string instanceId, double x, double y)
    {
        if (_layout is null) return;
        var item = _layout.Widgets.FirstOrDefault(w => w.InstanceId == instanceId);
        if (item is null) return;
        item.X = x;
        item.Y = y;
        _store.Save(_layout);
    }

    public void ChangeSize(string instanceId, WidgetSize size)
    {
        if (_layout is null) return;
        var item = _layout.Widgets.FirstOrDefault(w => w.InstanceId == instanceId);
        if (item is null) return;
        var def = WidgetCatalog.Find(item.WidgetId);
        if (def is not null && !def.AllowedSizes.Contains(size))
            return;
        item.Size = size;
        item.CustomWidth = 0;
        item.CustomHeight = 0;
        _store.Save(_layout);
        if (_windows.TryGetValue(instanceId, out var window))
            window.ApplySettings(item, _layout.Settings);
    }

    public void HideWidget(string instanceId)
    {
        if (_layout is null) return;
        var item = _layout.Widgets.FirstOrDefault(w => w.InstanceId == instanceId);
        if (item is null) return;
        item.Hidden = true;
        _store.Save(_layout);
        SyncWindows();
    }

    public async Task OpenScreenAsync(string screen)
    {
        if (await QaidScreenIpc.TryOpenScreenAsync(screen))
            return;
        QaidScreenIpc.LaunchQaid(screen);
    }

    public void Dispose()
    {
        _refreshTimer.Stop();
        _watchTimer.Stop();
        _watcher?.Dispose();
        _tray?.Dispose();
        foreach (var window in _windows.Values)
            window.Close();
        _windows.Clear();
        _runtime?.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    private async Task ReloadAsync()
    {
        try
        {
            var session = _store.LoadSession();
            if (session is null)
            {
                ShowTrayMessage("ودجات قيد", "سجّل الدخول إلى قيد مرة واحدة لتفعيل الودجات.");
                return;
            }

            if (_runtime is null || _runtime.Session.UserId != session.UserId)
            {
                if (_runtime is not null)
                    await _runtime.DisposeAsync();
                _runtime = await WidgetRuntime.StartAsync(AppDomain.CurrentDomain.BaseDirectory);
            }

            _layout = _store.LoadOrCreate(session.UserId, session.Username);
            _layout.Settings.UseDarkTheme = ReadDarkPreference();
            RestoreCache(session.UserId);
            ApplyRefreshInterval();
            SyncWindows();
            await RefreshAllAsync(false);
        }
        catch (Exception ex)
        {
            Log(ex);
            ShowTrayMessage("ودجات قيد", ex.Message);
        }
    }

    private async Task RefreshAllAsync(bool force)
    {
        if (_busy || _runtime is null || _layout is null || !_layout.Settings.Enabled)
            return;
        if (_layout.Settings.RefreshMode == WidgetRefreshMode.Manual && !force)
            return;

        _busy = true;
        try
        {
            var ids = _layout.Widgets.Where(w => w.Enabled && !w.Hidden).Select(w => w.WidgetId).Distinct();
            foreach (var id in ids)
                await RefreshWidgetAsync(id, force);
        }
        finally
        {
            _busy = false;
        }
    }

    private void SyncWindows()
    {
        if (_layout is null)
            return;

        var visible = _layout.Settings.Enabled && !_layout.Settings.TemporarilyHidden
                      ? _layout.Widgets.Where(w => w.Enabled && !w.Hidden && _runtime!.Permissions.CanAccess(WidgetCatalog.Find(w.WidgetId)!)).ToList()
                      : [];

        foreach (var stale in _windows.Keys.Except(visible.Select(v => v.InstanceId)).ToList())
        {
            _windows[stale].Close();
            _windows.Remove(stale);
        }

        var monitor = WidgetDesktopBounds.GetWorkArea(_layout.Settings.MonitorIndex);
        foreach (var instance in visible)
        {
            var (width, height) = WidgetMetrics.GetSize(instance);
            instance.X = Math.Clamp(instance.X, monitor.Left, Math.Max(monitor.Left, monitor.Right - width));
            instance.Y = Math.Clamp(instance.Y, monitor.Top, Math.Max(monitor.Top, monitor.Bottom - height));

            if (!_windows.TryGetValue(instance.InstanceId, out var window))
            {
                window = new WidgetWindow(this, instance, _layout.Settings);
                _windows[instance.InstanceId] = window;
                window.Show();
            }
            else
            {
                window.ApplySettings(instance, _layout.Settings);
            }

            if (_snapshots.TryGetValue(instance.WidgetId, out var snap))
                window.Bind(snap);
        }
    }

    private async Task OnWatchTickAsync()
    {
        try
        {
            var sessionChanged = StampChanged(WidgetPaths.SessionFile, ref _sessionStamp);
            var layoutChanged = false;
            var session = _store.LoadSession();
            if (session is not null)
                layoutChanged = StampChanged(WidgetPaths.LayoutFile(session.UserId), ref _layoutStamp);

            if (sessionChanged || layoutChanged || File.Exists(WidgetPaths.CommandFile))
            {
                try { File.Delete(WidgetPaths.CommandFile); } catch { /* ignore */ }
                await ReloadAsync();
            }

            var hideFullscreen = _layout?.Settings.HideOnFullscreen == true && FullscreenDetector.IsForegroundFullscreen();
            foreach (var window in _windows.Values)
            {
                if (hideFullscreen || _layout?.Settings.TemporarilyHidden == true)
                    window.Hide();
                else if (!window.IsVisible)
                    window.Show();
            }
        }
        catch (Exception ex)
        {
            Log(ex);
        }
    }

    private void ApplyRefreshInterval()
    {
        _refreshTimer.Stop();
        var seconds = _layout?.Settings.RefreshIntervalSeconds ?? 120;
        if (seconds <= 0)
            return;
        _refreshTimer.Interval = TimeSpan.FromSeconds(seconds);
        _refreshTimer.Start();
    }

    private void RestoreCache(int userId)
    {
        foreach (var kv in _store.LoadCache(userId))
            _snapshots[kv.Key] = kv.Value;
    }

    private void PersistCache()
    {
        if (_layout is null) return;
        _store.SaveCache(_layout.UserId, _snapshots);
    }

    private void ApplyStale(string widgetId)
    {
        if (!_snapshots.TryGetValue(widgetId, out var snap))
            return;
        snap.IsStale = true;
        snap.HasError = true;
        foreach (var window in _windows.Values.Where(w => w.WidgetId == widgetId))
            window.Bind(snap);
    }

    private void CreateTray()
    {
        _tray = new NotifyIcon
        {
            Visible = true,
            Text = "ودجات قيد",
            Icon = LoadIcon()
        };
        var menu = new ContextMenuStrip();
        menu.Items.Add("تحديث الكل", null, async (_, _) => await RefreshAllAsync(true));
        menu.Items.Add("إظهار / إخفاء الودجات", null, (_, _) => ToggleHidden());
        menu.Items.Add("فتح إدارة الودجات", null, async (_, _) => await OpenScreenAsync("DesktopWidgets"));
        menu.Items.Add("إغلاق", null, (_, _) => System.Windows.Application.Current.Shutdown());
        _tray.ContextMenuStrip = menu;
        _tray.DoubleClick += (_, _) => ToggleHidden();
    }

    private void ToggleHidden()
    {
        if (_layout is null) return;
        _layout.Settings.TemporarilyHidden = !_layout.Settings.TemporarilyHidden;
        _store.Save(_layout);
        SyncWindows();
    }

    private void WatchFiles()
    {
        _watcher = new FileSystemWatcher(WidgetPaths.RootFolder)
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName,
            EnableRaisingEvents = true
        };
        _watcher.Changed += (_, e) =>
        {
            if (e.Name is null) return;
            if (e.Name.StartsWith("cache-", StringComparison.OrdinalIgnoreCase)) return;
            if (e.Name.Equals("host.log", StringComparison.OrdinalIgnoreCase)) return;
            WidgetHostProcess.NotifyHost();
        };
    }

    private static bool StampChanged(string path, ref DateTime stamp)
    {
        if (!File.Exists(path))
            return false;
        var write = File.GetLastWriteTimeUtc(path);
        if (write <= stamp)
            return false;
        stamp = write;
        return true;
    }

    private static bool ReadDarkPreference()
    {
        try
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AlMuhasib", "user-preferences.json");
            if (!File.Exists(path)) return false;
            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
            return doc.RootElement.TryGetProperty("IsDarkTheme", out var dark) && dark.GetBoolean()
                   || doc.RootElement.TryGetProperty("isDarkTheme", out dark) && dark.GetBoolean();
        }
        catch
        {
            return false;
        }
    }

    private static System.Drawing.Icon LoadIcon()
    {
        var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "qayd-icon.ico");
        return File.Exists(path) ? new System.Drawing.Icon(path) : System.Drawing.SystemIcons.Application;
    }

    private void ShowTrayMessage(string title, string text) =>
        _tray?.ShowBalloonTip(2500, title, text, ToolTipIcon.Info);

    private static void Log(Exception ex)
    {
        try
        {
            File.AppendAllText(WidgetPaths.HostLogFile, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\n");
        }
        catch { /* ignore */ }
    }
}
