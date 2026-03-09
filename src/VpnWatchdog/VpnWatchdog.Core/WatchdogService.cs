using Microsoft.Extensions.Logging;
using VpnWatchdog.Shared;

namespace VpnWatchdog.Core;

/// <summary>
/// MVP：单进程看门狗实现（可被 WPF 直接托管）
/// MVP: in-process watchdog implementation (hosted by WPF app)
/// </summary>
public sealed class WatchdogService : IWatchdogService, IDisposable
{
    private readonly ILogger<WatchdogService> _log;
    private readonly IVpnAdapter _vpn;
    private readonly INetworkProbe _probe;
    private readonly AppConfig _cfg;

    private readonly object _sync = new();

    private CancellationTokenSource? _cts;
    private Task? _loopTask;

    private bool _paused;
    private string? _pauseReason;

    private int _failureCount;
    private DateTimeOffset _lastReconnectAttemptAt = DateTimeOffset.MinValue;
    private DateTimeOffset _reconnectSuppressedUntil = DateTimeOffset.MinValue;
    private string? _reconnectSuppressedReason;
    private TimeSpan? _nextRetryIn;

    // 最近一次观测到的 VPN/网络快照（用于 IPC/UI 展示）
    // Last observed VPN/network snapshots (for IPC/UI display)
    private VpnStatus? _lastVpn;
    private NetworkHealth? _lastNet;

    private DateTimeOffset? _pausedUntil;

    private WatchdogSnapshot _snapshot = new(
        WatchdogState.Stopped,
        "Stopped",
        0,
        null,
        null,
        DateTimeOffset.UtcNow,
        null,
        null);

    public WatchdogService(
        ILogger<WatchdogService> log,
        IVpnAdapter vpn,
        INetworkProbe probe,
        AppConfig cfg)
    {
        _log = log;
        _vpn = vpn;
        _probe = probe;
        _cfg = cfg;
    }

    public WatchdogSnapshot GetSnapshot()
    {
        lock (_sync)
        {
            return _snapshot;
        }
    }

    public Task StartAsync(CancellationToken ct)
    {
        lock (_sync)
        {
            if (_cts != null) return Task.CompletedTask;

            _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            _loopTask = Task.Run(() => LoopAsync(_cts.Token));

            SetSnapshotUnsafe(WatchdogState.Running, "Running");
        }

        _log.LogInformation("Watchdog started. VpnEntryName={VpnEntryName} Probe={Host}:{Port}",
            _cfg.VpnEntryName, _cfg.ProbeHost, _cfg.ProbePort);

        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken ct)
    {
        Task? task;
        lock (_sync)
        {
            if (_cts == null) return;
            _cts.Cancel();
            task = _loopTask;
            _cts.Dispose();
            _cts = null;
            _loopTask = null;

            SetSnapshotUnsafe(WatchdogState.Stopped, "Stopped");
        }

        if (task != null)
        {
            try { await task.WaitAsync(ct); } catch { /* ignore */ }
        }

        _log.LogInformation("Watchdog stopped.");
    }

    public Task SetManualPauseAsync(bool paused, string? reason, CancellationToken ct)
    {
        lock (_sync)
        {
            _paused = paused;
            _pauseReason = reason;
            _pausedUntil = null;

            if (_paused)
            {
                SetSnapshotUnsafe(WatchdogState.Paused, $"Paused: {reason}");
            }
            else
            {
                SetSnapshotUnsafe(WatchdogState.Running, "Running");
            }
        }

        _log.LogInformation("Manual pause changed. Paused={Paused} Reason={Reason}", paused, reason);
        return Task.CompletedTask;
    }

    /// <summary>
    /// 暂停一段时间 / Pause for duration
    /// </summary>
    public Task PauseForAsync(TimeSpan duration, string? reason, CancellationToken ct)
    {
        if (duration <= TimeSpan.Zero)
            return SetManualPauseAsync(true, reason ?? "Paused", ct);

        lock (_sync)
        {
            _paused = true;
            _pauseReason = reason;
            _pausedUntil = DateTimeOffset.UtcNow.Add(duration);
            SetSnapshotUnsafe(WatchdogState.Paused, $"Paused: {reason}");
        }

        _log.LogInformation("Paused for {Duration}. Reason={Reason}", duration, reason);
        return Task.CompletedTask;
    }

    public async Task TriggerReconnectAsync(string reason, CancellationToken ct)
    {
        // 防抖 / Debounce + 703 冷却 / cooldown
        var now = DateTimeOffset.UtcNow;
        var minInterval = TimeSpan.FromSeconds(Math.Max(1, _cfg.MinReconnectIntervalSeconds));

        lock (_sync)
        {
            if (now < _reconnectSuppressedUntil)
            {
                var remaining = _reconnectSuppressedUntil - now;
                _nextRetryIn = remaining;
                var why = _reconnectSuppressedReason ?? "suppressed";
                _log.LogInformation("Reconnect suppressed. Remaining={Remaining}s Reason={Reason}", remaining.TotalSeconds, why);
                SetSnapshotUnsafe(WatchdogState.BackoffWaiting, $"Reconnect suppressed ({why}), wait {remaining.TotalSeconds:0}s");
                return;
            }

            if (now - _lastReconnectAttemptAt < minInterval)
            {
                _log.LogInformation("Reconnect debounced. Reason={Reason}", reason);
                return;
            }
            _lastReconnectAttemptAt = now;
            SetSnapshotUnsafe(WatchdogState.Reconnecting, $"Reconnecting: {reason}");
        }

        using var _ = _log.BeginScope(new Dictionary<string, object>
        {
            ["EventName"] = "ReconnectAttempt",
            ["CorrelationId"] = Guid.NewGuid(),
            ["Reason"] = reason,
            ["VpnEntryName"] = _cfg.VpnEntryName,
        });

        _log.LogWarning("Reconnect triggered. Reason={Reason}", reason);

        try
        {
            // 安全优先：先尝试直接连接，不要一上来就断开。
            // Safety first: try connect first, do NOT disconnect upfront.
            // 这样即使 LocalSystem 无法连接（例如凭据缺失），也不会把当前已连上的 VPN 断掉，避免 Telegram 断联。
            await _vpn.ConnectAsync(_cfg.VpnEntryName, ct);

            lock (_sync)
            {
                _nextRetryIn = null;
            }
        }
        catch (Exception ex)
        {
            lock (_sync)
            {
                _failureCount++;
            }

            // 703 属于“需要交互/服务无交互会话无法读取凭据”的可重试临时状态：
            // - 降级为 Warning
            // - 进入冷却期，避免刷屏与无意义重试
            if (ex is System.InvalidOperationException ioe && ioe.Message.Contains("code=703"))
            {
                var cooldown = TimeSpan.FromSeconds(Math.Max(30, _cfg.Transient703CooldownSeconds));
                lock (_sync)
                {
                    _reconnectSuppressedUntil = DateTimeOffset.UtcNow.Add(cooldown);
                    _reconnectSuppressedReason = "703";
                    _nextRetryIn = cooldown;
                    SetSnapshotUnsafe(WatchdogState.BackoffWaiting, $"Reconnect suppressed (703): wait {cooldown.TotalSeconds:0}s");
                }

                _log.LogWarning(ex, "Reconnect transient (703). Suppressing reconnect for {Cooldown}s.", cooldown.TotalSeconds);
                return;
            }

            // 失败时不主动断开，避免把网络踢掉。
            _log.LogError(ex, "Reconnect failed (connect-first, no-disconnect).");
        }
        finally
        {
            lock (_sync)
            {
                if (!_paused)
                    SetSnapshotUnsafe(WatchdogState.Running, "Running");
            }
        }
    }

    private async Task LoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                bool paused;
                lock (_sync) paused = _paused;

                if (paused)
                {
                    DateTimeOffset? until;
                    lock (_sync) until = _pausedUntil;

                    if (until.HasValue && DateTimeOffset.UtcNow >= until.Value)
                    {
                        await SetManualPauseAsync(false, null, ct);
                    }
                    else
                    {
                        // paused: sleep a bit and continue
                        await Task.Delay(TimeSpan.FromSeconds(1), ct);
                        continue;
                    }
                }

                var vpnStatus = await _vpn.GetStatusAsync(_cfg.VpnEntryName, ct);
                var net = await _probe.ProbeAsync(_cfg.ProbeHost, _cfg.ProbePort, ct);

                lock (_sync)
                {
                    _lastVpn = vpnStatus;
                    _lastNet = net;

                    var summary = net.Ok
                        ? "Network OK"
                        : (net.FailureReason is null ? "Network FAIL" : $"Network FAIL: {net.FailureReason}");

                    SetSnapshotUnsafe(WatchdogState.Running, summary, vpnStatus, net);

                    if (net.Ok)
                    {
                        _failureCount = 0;
                        _nextRetryIn = null;
                    }
                }

                if (!net.Ok)
                {
                    var retryDelay = ComputeBackoffDelay();

                    // DNS 解析失败（11001）时，通常不是 VPN 本身坏了；频繁 rasdial 反而会制造更多噪音。
                    // When DNS fails, skip reconnect (optional) and just backoff + retry probe.
                    var isDnsFailure = string.Equals(net.FailureReason, "DNS_HOST_NOT_FOUND(11001)", StringComparison.OrdinalIgnoreCase);
                    var skipReconnect = isDnsFailure && _cfg.SkipReconnectOnDnsFailure;

                    lock (_sync)
                    {
                        _nextRetryIn = retryDelay;
                        _lastVpn = vpnStatus;
                        _lastNet = net;
                        var label = skipReconnect ? "Backoff (DNS):" : "Backoff:";
                        SetSnapshotUnsafe(WatchdogState.BackoffWaiting, $"{label} {retryDelay.TotalSeconds:0}s", vpnStatus, net);
                    }

                    if (!skipReconnect)
                    {
                        await TriggerReconnectAsync("Health check failed", ct);
                    }
                    else
                    {
                        _log.LogWarning("Probe DNS failure (11001). Skip reconnect; backoff and retry.");
                    }

                    await Task.Delay(retryDelay, ct);
                }
                else
                {
                    await Task.Delay(TimeSpan.FromSeconds(_cfg.ProbeIntervalSeconds), ct);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "Watchdog loop fault.");
                lock (_sync)
                {
                    SetSnapshotUnsafe(WatchdogState.Faulted, ex.Message);
                }
                await Task.Delay(TimeSpan.FromSeconds(5), ct);
            }
        }
    }

    private TimeSpan ComputeBackoffDelay()
    {
        int fails;
        lock (_sync) fails = Math.Max(0, _failureCount);

        var baseSec = Math.Max(1, _cfg.BackoffBaseSeconds);
        var maxSec = Math.Max(baseSec, _cfg.BackoffMaxSeconds);

        var exp = Math.Max(0, fails - 1);
        var raw = baseSec * Math.Pow(_cfg.BackoffMultiplier, exp);
        var sec = (int)Math.Round(Math.Min(maxSec, raw));
        return TimeSpan.FromSeconds(sec);
    }

    private void SetSnapshotUnsafe(WatchdogState state, string summary, VpnStatus? vpn = null, NetworkHealth? net = null)
    {
        TimeSpan? pauseRemaining = null;
        if (_paused && _pausedUntil.HasValue)
        {
            var rem = _pausedUntil.Value - DateTimeOffset.UtcNow;
            pauseRemaining = rem > TimeSpan.Zero ? rem : TimeSpan.Zero;
        }

        // 如果调用方没传 vpn/net，就用最近一次观测值补齐
        // If caller didn't pass vpn/net, fill with last observed
        vpn ??= _lastVpn;
        net ??= _lastNet;

        _snapshot = new WatchdogSnapshot(
            state,
            summary,
            _failureCount,
            _nextRetryIn,
            pauseRemaining,
            DateTimeOffset.UtcNow,
            vpn,
            net);
    }

    public void Dispose()
    {
        _cts?.Cancel();
        _cts?.Dispose();
    }
}
