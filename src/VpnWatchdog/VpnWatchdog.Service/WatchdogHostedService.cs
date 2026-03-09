using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using VpnWatchdog.Core;

namespace VpnWatchdog.Service;

/// <summary>
/// 托管 WatchdogService 到 Windows Service 生命周期
/// Host WatchdogService under Windows Service lifetime
/// </summary>
public sealed class WatchdogHostedService : IHostedService
{
    private readonly ILogger<WatchdogHostedService> _log;
    private readonly IWatchdogService _watchdog;

    public WatchdogHostedService(ILogger<WatchdogHostedService> log, IWatchdogService watchdog)
    {
        _log = log;
        _watchdog = watchdog;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        _log.LogInformation("Windows Service starting...");
        await _watchdog.StartAsync(cancellationToken);

        // 开机即自动连接 VPN + 开启看门狗（无需 UI 登录）
        // Auto-connect VPN + enable watchdog on boot (no UI required)
        try
        {
            await _watchdog.TriggerReconnectAsync("Service startup auto-connect", cancellationToken);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Auto-connect on service startup failed.");
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        _log.LogInformation("Windows Service stopping...");
        await _watchdog.StopAsync(cancellationToken);
    }
}
