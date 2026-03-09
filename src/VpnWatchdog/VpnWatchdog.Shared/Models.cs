namespace VpnWatchdog.Shared;

/// <summary>
/// VPN 链路状态（连接层） / VPN link state (connection-level)
/// </summary>
public enum VpnLinkState
{
    Unknown = 0,
    Disconnected = 1,
    Connecting = 2,
    Connected = 3,
    Disconnecting = 4,
}

/// <summary>
/// 看门狗运行状态（业务层） / Watchdog state (business-level)
/// </summary>
public enum WatchdogState
{
    Stopped = 0,
    Running = 1,
    Paused = 2,
    Reconnecting = 3,
    BackoffWaiting = 4,
    Faulted = 5,
}

/// <summary>
/// VPN 状态快照 / VPN status snapshot
/// </summary>
public sealed record VpnStatus(
    VpnLinkState LinkState,
    int? LastErrorCode,
    string? LastErrorMessage,
    DateTimeOffset ObservedAt);

/// <summary>
/// 网络探测结果 / Network probe result
/// </summary>
public sealed record NetworkHealth(
    bool Ok,
    string TargetHost,
    int TargetPort,
    TimeSpan Latency,
    string? FailureReason,
    DateTimeOffset ObservedAt);

/// <summary>
/// 看门狗对外快照（给 UI 用） / Watchdog snapshot (for UI)
/// </summary>
public sealed record WatchdogSnapshot(
    WatchdogState State,
    string Summary,
    int ConsecutiveFailures,
    TimeSpan? NextRetryIn,
    TimeSpan? PauseRemaining,
    DateTimeOffset ObservedAt,
    VpnStatus? Vpn,
    NetworkHealth? Network);

/// <summary>
/// 配置（MVP 版） / Configuration (MVP)
/// </summary>
public sealed class AppConfig
{
    /// <summary>
    /// VPN 连接条目名称（RAS 条目名） / VPN entry name (RAS entry)
    /// </summary>
    public string VpnEntryName { get; set; } = "01.lynx";

    /// <summary>
    /// 健康探测目标主机 / Probe target host
    /// </summary>
    public string ProbeHost { get; set; } = "api.telegram.org";

    /// <summary>
    /// 健康探测目标端口 / Probe target port
    /// </summary>
    public int ProbePort { get; set; } = 443;

    /// <summary>
    /// 探测间隔秒 / Probe interval seconds
    /// </summary>
    public int ProbeIntervalSeconds { get; set; } = 30;

    /// <summary>
    /// 最短重连间隔秒（防抖）/ Min reconnect interval seconds (debounce)
    /// </summary>
    public int MinReconnectIntervalSeconds { get; set; } = 15;

    /// <summary>
    /// 退避基准秒 / Backoff base seconds
    /// </summary>
    public int BackoffBaseSeconds { get; set; } = 30;

    /// <summary>
    /// 退避上限秒 / Backoff max seconds
    /// </summary>
    public int BackoffMaxSeconds { get; set; } = 300;

    /// <summary>
    /// 退避倍率（指数） / Backoff multiplier
    /// </summary>
    public double BackoffMultiplier { get; set; } = 1.5;

    /// <summary>
    /// 遇到 rasdial 703（服务无法交互）后的冷却时间（秒）。
    /// Cooldown seconds after rasdial 703 (no user interaction in service).
    /// </summary>
    public int Transient703CooldownSeconds { get; set; } = 300;

    /// <summary>
    /// DNS 解析失败（11001）时是否跳过 VPN 重连。
    /// Skip VPN reconnect when probe fails due to DNS host-not-found (11001).
    /// </summary>
    public bool SkipReconnectOnDnsFailure { get; set; } = true;
}
