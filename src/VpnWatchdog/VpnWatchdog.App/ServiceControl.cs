using System.Diagnostics;
using System.ServiceProcess;

namespace VpnWatchdog.App;

/// <summary>
/// 启动/停止 Windows Service。
/// Start/Stop Windows Service.
/// 
/// 说明：如果 MSI 已放开服务权限（允许普通用户 start/stop），则这里可以直接调用 ServiceController。
/// Note: If MSI grants service permissions (allow normal users to start/stop), we can use ServiceController directly.
/// </summary>
public static class ServiceControl
{
    private const string ServiceName = "VpnWatchdog";

    // Fallback tasks (older builds / when permissions not granted)
    private const string StartTask = "VpnWatchdog_Service_Start";
    private const string StopTask = "VpnWatchdog_Service_Stop";

    public static async Task TryStartServiceAsync()
    {
        if (await TryStartStopViaServiceControllerAsync(start: true))
            return;

        await TryRunTaskAsync(StartTask);
    }

    public static async Task TryStopServiceAsync()
    {
        if (await TryStartStopViaServiceControllerAsync(start: false))
            return;

        await TryRunTaskAsync(StopTask);
    }

    private static async Task<bool> TryStartStopViaServiceControllerAsync(bool start)
    {
        try
        {
            using var sc = new ServiceController(ServiceName);

            if (start)
            {
                if (sc.Status == ServiceControllerStatus.Running || sc.Status == ServiceControllerStatus.StartPending)
                    return true;

                sc.Start();
                sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(8));
                return true;
            }
            else
            {
                if (sc.Status == ServiceControllerStatus.Stopped || sc.Status == ServiceControllerStatus.StopPending)
                    return true;

                sc.Stop();
                sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(8));
                return true;
            }
        }
        catch
        {
            return false;
        }
    }

    private static async Task TryRunTaskAsync(string taskName)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "schtasks.exe",
                Arguments = $"/Run /TN \"{taskName}\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };

            using var p = Process.Start(psi);
            if (p == null) return;

            await p.WaitForExitAsync();
        }
        catch
        {
            // best-effort, do not crash UI
        }
    }
}
