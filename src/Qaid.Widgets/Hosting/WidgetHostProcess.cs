using System.Diagnostics;
using System.IO;
using Microsoft.Win32;
using Qaid.Widgets.Config;

namespace Qaid.Widgets.Hosting;

public static class WidgetHostProcess
{
    public const string RunKeyName = "QaidDesktopWidgets";

    public static string? FindHostExe(string? baseDirectory = null)
    {
        var root = baseDirectory ?? AppDomain.CurrentDomain.BaseDirectory;
        var candidate = Path.Combine(root, WidgetPaths.HostExeName);
        if (File.Exists(candidate))
            return candidate;

        var debug = Path.GetFullPath(Path.Combine(root, @"..\..\..\..\Qaid.WidgetHost\bin\Debug\net10.0-windows\Qaid.WidgetHost.exe"));
        return File.Exists(debug) ? debug : null;
    }

    public static bool IsRunning()
    {
        try
        {
            return Process.GetProcessesByName(WidgetPaths.HostProcessName).Length > 0;
        }
        catch
        {
            return false;
        }
    }

    public static bool TryStart(string? baseDirectory = null)
    {
        if (IsRunning())
            return true;

        var exe = FindHostExe(baseDirectory);
        if (exe is null)
            return false;

        Process.Start(new ProcessStartInfo
        {
            FileName = exe,
            WorkingDirectory = Path.GetDirectoryName(exe) ?? AppDomain.CurrentDomain.BaseDirectory,
            UseShellExecute = true
        });
        return true;
    }

    public static void Stop()
    {
        foreach (var process in Process.GetProcessesByName(WidgetPaths.HostProcessName))
        {
            try
            {
                process.CloseMainWindow();
                if (!process.WaitForExit(1500))
                    process.Kill(entireProcessTree: true);
            }
            catch
            {
                // ignore
            }
            finally
            {
                process.Dispose();
            }
        }
    }

    public static void ApplyWindowsStartup(bool enabled, string? baseDirectory = null)
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true)
                        ?? Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        if (key is null)
            return;

        if (!enabled)
        {
            key.DeleteValue(RunKeyName, throwOnMissingValue: false);
            return;
        }

        var exe = FindHostExe(baseDirectory);
        if (exe is null)
            return;
        key.SetValue(RunKeyName, $"\"{exe}\"");
    }

    public static void NotifyHost()
    {
        try
        {
            File.WriteAllText(WidgetPaths.CommandFile, DateTime.UtcNow.Ticks.ToString());
        }
        catch
        {
            // ignore
        }
    }
}
