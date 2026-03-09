using VpnWatchdog.Shared;

namespace VpnWatchdog.Core;

/// <summary>
/// VPN 适配器接口 / VPN adapter interface
/// </summary>
public interface IVpnAdapter
{
    /// <summary>
    /// 获取 VPN 状态 / Get VPN status
    /// </summary>
    Task<VpnStatus> GetStatusAsync(string vpnEntryName, CancellationToken ct);

    /// <summary>
    /// 连接 VPN / Connect VPN
    /// </summary>
    Task ConnectAsync(string vpnEntryName, CancellationToken ct);

    /// <summary>
    /// 断开 VPN / Disconnect VPN
    /// </summary>
    Task DisconnectAsync(string vpnEntryName, CancellationToken ct);
}

/// <summary>
/// 网络探测接口 / Network probe
/// </summary>
public interface INetworkProbe
{
    Task<NetworkHealth> ProbeAsync(string host, int port, CancellationToken ct);
}

/// <summary>
/// 看门狗服务 / Watchdog service
/// </summary>
public interface IWatchdogService
{
    WatchdogSnapshot GetSnapshot();

    Task StartAsync(CancellationToken ct);
    Task StopAsync(CancellationToken ct);

    Task SetManualPauseAsync(bool paused, string? reason, CancellationToken ct);

    Task TriggerReconnectAsync(string reason, CancellationToken ct);
}
