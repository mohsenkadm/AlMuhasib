using System.IO;
using System.Windows;
using System.Windows.Threading;
using Qaid.Widgets.Config;
using Qaid.Widgets.Hosting;

namespace Qaid.WidgetHost;

public partial class App : System.Windows.Application
{
    private Mutex? _mutex;
    private HostController? _controller;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        _mutex = new Mutex(true, WidgetPaths.MutexName, out var created);
        if (!created)
        {
            WidgetHostProcess.NotifyHost();
            Shutdown();
            return;
        }

        _controller = new HostController();
        _controller.Start();
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        try
        {
            File.AppendAllText(WidgetPaths.HostLogFile, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {e.Exception}\n");
        }
        catch
        {
            /* ignore */
        }

        e.Handled = true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _controller?.Dispose();
        try { _mutex?.ReleaseMutex(); } catch { /* ignore */ }
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
