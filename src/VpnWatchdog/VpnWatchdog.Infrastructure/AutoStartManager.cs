using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Logging;

namespace VpnWatchdog.Infrastructure;

/// <summary>
/// 开机自启（计划任务）管理 / Auto-start (Task Scheduler) manager
/// 
/// 设计目标 / Design goals:
/// - 不需要管理员权限（尽量使用当前用户 Logon 触发）
/// - 可检测是否已安装
/// - 可安装/更新/卸载
/// </summary>
public sealed class AutoStartManager
{
    private readonly ILogger<AutoStartManager> _log;

    /// <summary>
    /// 计划任务名称 / Scheduled task name
    /// </summary>
    public const string TaskName = "VpnWatchdog_AutoStart";

    public AutoStartManager(ILogger<AutoStartManager> log)
    {
        _log = log;
    }

    /// <summary>
    /// 检查是否存在自启任务 / Check if autostart task exists
    /// </summary>
    public async Task<bool> IsInstalledAsync(CancellationToken ct)
    {
        var (code, output) = await RunAsync("schtasks.exe", $"/Query /TN \"{TaskName}\"", ct);
        if (code == 0) return true;

        // schtasks 在未找到任务时会返回非 0
        return false;
    }

    /// <summary>
    /// 安装或更新自启任务 / Install or update autostart task
    /// </summary>
    /// <param name="exePath">要自启的 exe 完整路径 / full path to exe</param>
    public async Task InstallOrUpdateAsync(string exePath, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(exePath)) throw new ArgumentException("exePath is empty", nameof(exePath));

        // /SC ONLOGON: user logon trigger (no admin usually)
        // /RL LIMITED: run with least privileges
        // /F: force update
        var tr = Quote(exePath);
        var args = $"/Create /F /SC ONLOGON /RL LIMITED /TN \"{TaskName}\" /TR {tr}";

        var (code, output) = await RunAsync("schtasks.exe", args, ct);
        if (code != 0)
        {
            _log.LogError("Failed to create scheduled task. ExitCode={ExitCode} Output={Output}", code, output);
            throw new InvalidOperationException($"schtasks create failed (code={code}): {output}");
        }

        _log.LogInformation("Scheduled task installed/updated. TaskName={TaskName} ExePath={ExePath}", TaskName, exePath);
    }

    /// <summary>
    /// 卸载自启任务 / Uninstall autostart task
    /// </summary>
    public async Task UninstallAsync(CancellationToken ct)
    {
        var (code, output) = await RunAsync("schtasks.exe", $"/Delete /F /TN \"{TaskName}\"", ct);
        if (code != 0)
        {
            // 不存在也可能返回非 0，这里只记录。
            _log.LogWarning("Failed to delete scheduled task (maybe not exists). ExitCode={ExitCode} Output={Output}", code, output);
            return;
        }

        _log.LogInformation("Scheduled task deleted. TaskName={TaskName}", TaskName);
    }

    private static string Quote(string s) => "\"" + s.Replace("\"", "\\\"") + "\"";

    private static async Task<(int exitCode, string output)> RunAsync(string fileName, string arguments, CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        using var p = new Process { StartInfo = psi };
        p.Start();

        var stdOutTask = p.StandardOutput.ReadToEndAsync();
        var stdErrTask = p.StandardError.ReadToEndAsync();

        await p.WaitForExitAsync(ct);

        var stdout = await stdOutTask;
        var stderr = await stdErrTask;

        var combined = (stdout + "\n" + stderr).Trim();
        return (p.ExitCode, combined);
    }
}
