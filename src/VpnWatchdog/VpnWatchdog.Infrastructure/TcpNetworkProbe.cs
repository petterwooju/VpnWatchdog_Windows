using System.Diagnostics;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using VpnWatchdog.Core;
using VpnWatchdog.Shared;

namespace VpnWatchdog.Infrastructure;

/// <summary>
/// TCP 端口探测（用于 api.telegram.org:443）
/// TCP connect probe (for api.telegram.org:443)
/// </summary>
public sealed class TcpNetworkProbe : INetworkProbe
{
    private readonly ILogger<TcpNetworkProbe> _log;

    public TcpNetworkProbe(ILogger<TcpNetworkProbe> log)
    {
        _log = log;
    }

    public async Task<NetworkHealth> ProbeAsync(string host, int port, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            using var client = new TcpClient();
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(8));

            await client.ConnectAsync(host, port, timeoutCts.Token);
            sw.Stop();

            return new NetworkHealth(true, host, port, sw.Elapsed, null, DateTimeOffset.UtcNow);
        }
        catch (OperationCanceledException oce)
        {
            sw.Stop();
            _log.LogDebug(oce, "Probe canceled/timeout. Host={Host} Port={Port}", host, port);
            return new NetworkHealth(false, host, port, sw.Elapsed, "PROBE_TIMEOUT_OR_CANCELED", DateTimeOffset.UtcNow);
        }
        catch (SocketException se)
        {
            sw.Stop();

            // 11001: Host not found (DNS failure) / 不知道这样的主机（DNS 解析失败）
            // Use a stable, non-localized failure reason for downstream logic.
            var reason = se.ErrorCode switch
            {
                11001 => "DNS_HOST_NOT_FOUND(11001)",
                _ => $"SOCKET_ERROR({se.ErrorCode})"
            };

            _log.LogDebug(se, "Probe failed. Host={Host} Port={Port} Reason={Reason}", host, port, reason);
            return new NetworkHealth(false, host, port, sw.Elapsed, reason, DateTimeOffset.UtcNow);
        }
        catch (Exception ex)
        {
            sw.Stop();
            _log.LogDebug(ex, "Probe failed. Host={Host} Port={Port}", host, port);
            return new NetworkHealth(false, host, port, sw.Elapsed, ex.Message, DateTimeOffset.UtcNow);
        }
    }
}
