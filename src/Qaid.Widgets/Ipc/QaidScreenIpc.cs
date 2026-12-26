using System.IO;
using System.IO.Pipes;
using System.Text;
using Qaid.Widgets.Config;

namespace Qaid.Widgets.Ipc;

public static class QaidScreenIpc
{
    public static Task<bool> TryOpenScreenAsync(string screenName, CancellationToken ct = default) =>
        TryOpenScreenAsync(screenName, TimeSpan.FromMilliseconds(600), ct);

    public static async Task<bool> TryOpenScreenAsync(string screenName, TimeSpan timeout, CancellationToken ct = default)
    {
        try
        {
            await using var client = new NamedPipeClientStream(".", WidgetPaths.QaidPipeName, PipeDirection.Out);
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(timeout);
            await client.ConnectAsync(timeoutCts.Token);
            var bytes = Encoding.UTF8.GetBytes(screenName);
            await client.WriteAsync(bytes, timeoutCts.Token);
            await client.FlushAsync(timeoutCts.Token);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// If قيد is already running, wait until its screen pipe is ready (login may still be open)
    /// and ask that instance to open the requested screen.
    /// </summary>
    public static async Task<bool> TryHandoffToRunningAppAsync(string screenName, CancellationToken ct = default)
    {
        if (await TryOpenScreenAsync(screenName, TimeSpan.FromMilliseconds(600), ct))
            return true;

        if (!IsAccountingAppRunning())
            return false;

        var deadline = DateTime.UtcNow.AddSeconds(25);
        while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
        {
            if (await TryOpenScreenAsync(screenName, TimeSpan.FromMilliseconds(800), ct))
                return true;

            if (!IsAccountingAppRunning())
                return false;

            await Task.Delay(400, ct);
        }

        return false;
    }

    public static bool IsAccountingAppRunning()
    {
        try
        {
            var currentId = Environment.ProcessId;
            return System.Diagnostics.Process.GetProcessesByName("AlMuhasib")
                .Any(process =>
                {
                    try { return process.Id != currentId; }
                    finally { process.Dispose(); }
                });
        }
        catch
        {
            return false;
        }
    }

    public static void LaunchQaid(string screenName, string? baseDirectory = null)
    {
        var root = baseDirectory ?? AppDomain.CurrentDomain.BaseDirectory;
        var exe = Path.Combine(root, "AlMuhasib.exe");
        if (!File.Exists(exe))
        {
            var debug = Path.GetFullPath(Path.Combine(root, @"..\..\..\..\AlMuhasib.UI\bin\Debug\net10.0-windows\AlMuhasib.exe"));
            if (File.Exists(debug))
                exe = debug;
        }

        if (!File.Exists(exe))
            return;

        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = exe,
            Arguments = $"--open-screen {screenName}",
            WorkingDirectory = Path.GetDirectoryName(exe) ?? root,
            UseShellExecute = true
        });
    }
}
