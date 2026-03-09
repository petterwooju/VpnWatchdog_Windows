using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using VpnWatchdog.Core;
using VpnWatchdog.Shared;

namespace VpnWatchdog.App.ViewModels;

/// <summary>
/// 主界面 VM（MVP） / Main window VM (MVP)
/// </summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly ILogger<MainViewModel> _log;
    private readonly IWatchdogService _watchdog;
    private readonly VpnWatchdog.Infrastructure.AutoStartManager _autoStart;
    private readonly VpnWatchdog.App.Ipc.PipeClient _pipe;

    public MainViewModel(
        ILogger<MainViewModel> log,
        IWatchdogService watchdog,
        VpnWatchdog.Infrastructure.AutoStartManager autoStart,
        VpnWatchdog.App.Ipc.PipeClient pipe)
    {
        _log = log;
        _watchdog = watchdog;
        _autoStart = autoStart;
        _pipe = pipe;

        AppTitle = "VPN 看门狗（VPN Watchdog）";
        StatusSummary = "Ready";
        VpnLinkState = "";
        ProbeState = "";
        NextRetry = "";
        PauseRemaining = "";
        ProbeTarget = "";
        Latency = "";
        FailureReason = "";
        PublicIp = "";
        Country = "";
        City = "";
        Isp = "";
        DownloadSpeed = "";
        UploadSpeed = "";
    }

    [ObservableProperty]
    private string _appTitle;

    [ObservableProperty]
    private string _statusSummary;

    [ObservableProperty]
    private WatchdogState _state;

    [ObservableProperty]
    private int _consecutiveFailures;

    [ObservableProperty]
    private string _vpnLinkState;

    [ObservableProperty]
    private string _probeState;

    [ObservableProperty]
    private string _nextRetry;

    [ObservableProperty]
    private string _pauseRemaining;

    [ObservableProperty]
    private string _probeTarget;

    [ObservableProperty]
    private string _latency;

    [ObservableProperty]
    private string _failureReason;

    [ObservableProperty]
    private string _publicIp;

    [ObservableProperty]
    private string _country;

    [ObservableProperty]
    private string _city;

    [ObservableProperty]
    private string _isp;

    [ObservableProperty]
    private string _downloadSpeed;

    [ObservableProperty]
    private string _uploadSpeed;

    // AutoStart 开关已不在 UI 里暴露（由 MSI 负责登录自启）
    [ObservableProperty]
    private bool _autoStartEnabled;

    public ObservableCollection<string> RecentEvents { get; } = new();

    public async Task InitializeAsync()
    {
        // 初始化 UI 开关：读取当前是否已安装自启任务
        // Initialize UI toggle based on whether scheduled task exists
        AutoStartEnabled = await _autoStart.IsInstalledAsync(CancellationToken.None);
        RefreshFromSnapshot();
    }

    public void RefreshFromSnapshot()
    {
        var snap = _watchdog.GetSnapshot();

        State = snap.State;
        StatusSummary = snap.Summary;
        ConsecutiveFailures = snap.ConsecutiveFailures;
        VpnLinkState = snap.Vpn?.LinkState.ToString() ?? "";
        ProbeState = snap.Network?.Ok == true ? "OK" : "FAIL";
    }

    /// <summary>
    /// 从 Service 拉取快照 / Pull snapshot from Service via IPC
    /// </summary>
    public async Task RefreshFromServiceAsync()
    {
        try
        {
            var resp = await _pipe.SendAsync(new IpcRequest(IpcRequestType.GetSnapshot), CancellationToken.None);
            if (resp.Ok && resp.Snapshot is not null)
            {
                var snap = resp.Snapshot;
                State = snap.State;
                StatusSummary = snap.Summary;
                ConsecutiveFailures = snap.ConsecutiveFailures;
                VpnLinkState = snap.Vpn?.LinkState.ToString() ?? "";
                ProbeState = snap.Network?.Ok == true ? "OK" : "FAIL";

                NextRetry = snap.NextRetryIn.HasValue ? $"{snap.NextRetryIn.Value.TotalSeconds:0}s" : "";
                PauseRemaining = snap.PauseRemaining.HasValue ? $"{snap.PauseRemaining.Value.TotalSeconds:0}s" : "";

                ProbeTarget = snap.Network is null ? "" : $"{snap.Network.TargetHost}:{snap.Network.TargetPort}";
                Latency = snap.Network is null ? "" : $"{snap.Network.Latency.TotalMilliseconds:0} ms";
                FailureReason = snap.Network?.FailureReason ?? "";
            }
            else
            {
                StatusSummary = "IPC FAIL: " + (resp.Error ?? "Unknown");
            }
        }
        catch (Exception ex)
        {
            StatusSummary = "IPC ERR: " + ex.Message;
        }
    }

    [RelayCommand]
    private async Task PauseWatchdogAsync()
    {
        _log.LogInformation("UI PauseWatchdog clicked.");
        RecentEvents.Insert(0, $"{DateTime.Now:HH:mm:ss} Watchdog paused");
        await _pipe.SendAsync(new IpcRequest(IpcRequestType.Pause, "Paused by user"), CancellationToken.None);
        await RefreshFromServiceAsync();
    }

    [RelayCommand]
    private async Task RestartWatchdogAsync()
    {
        _log.LogInformation("UI RestartWatchdog clicked.");
        RecentEvents.Insert(0, $"{DateTime.Now:HH:mm:ss} Watchdog restart");

        // Resume + connect (server-side behavior)
        await _pipe.SendAsync(new IpcRequest(IpcRequestType.Resume, "Restart watchdog"), CancellationToken.None);
        await RefreshFromServiceAsync();
    }

    [RelayCommand]
    private async Task ToggleAutoStartAsync()
    {
        try
        {
            // 注意：这里会修改系统计划任务（对外部环境有影响）。
            // Note: this will modify Task Scheduler on the machine.
            var exePath = Environment.ProcessPath ?? throw new InvalidOperationException("Cannot determine exe path.");

            if (!AutoStartEnabled)
            {
                await _autoStart.InstallOrUpdateAsync(exePath, CancellationToken.None);
                AutoStartEnabled = true;
                RecentEvents.Insert(0, $"{DateTime.Now:HH:mm:ss} Auto-start enabled");
            }
            else
            {
                await _autoStart.UninstallAsync(CancellationToken.None);
                AutoStartEnabled = false;
                RecentEvents.Insert(0, $"{DateTime.Now:HH:mm:ss} Auto-start disabled");
            }
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Toggle auto-start failed.");
            RecentEvents.Insert(0, $"{DateTime.Now:HH:mm:ss} Auto-start failed: {ex.Message}");
        }
    }
}
