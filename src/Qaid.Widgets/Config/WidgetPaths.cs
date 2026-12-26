using System.IO;

namespace Qaid.Widgets.Config;

public static class WidgetPaths
{
    public const string HostProcessName = "Qaid.WidgetHost";
    public const string HostExeName = "Qaid.WidgetHost.exe";
    public const string MutexName = @"Local\Qaid.WidgetHost.SingleInstance";
    public const string QaidPipeName = "Qaid.Accounting.WidgetIpc";
    public const string HostPipeName = "Qaid.WidgetHost.Ipc";

    public static string RootFolder
    {
        get
        {
            var folder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AlMuhasib",
                "widgets");
            Directory.CreateDirectory(folder);
            return folder;
        }
    }

    public static string SessionFile => Path.Combine(RootFolder, "session.json");
    public static string HostLogFile => Path.Combine(RootFolder, "host.log");
    public static string CommandFile => Path.Combine(RootFolder, "command.json");

    public static string LayoutFile(int userId) => Path.Combine(RootFolder, $"user-{userId}.json");
    public static string CacheFile(int userId) => Path.Combine(RootFolder, $"cache-{userId}.json");
}
