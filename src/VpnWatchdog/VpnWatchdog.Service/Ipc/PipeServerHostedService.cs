using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using VpnWatchdog.Core;
using VpnWatchdog.Shared;

namespace VpnWatchdog.Service.Ipc;

/// <summary>
/// Named Pipe IPC Server（MVP：请求-响应，UI 轮询）
/// Named Pipe IPC server (MVP: request/response, UI polling)
/// </summary>
public sealed class PipeServerHostedService : BackgroundService
{
    private readonly ILogger<PipeServerHostedService> _log;
    private readonly IWatchdogService _watchdog;
    private readonly IVpnAdapter _vpn;
    private readonly AppConfig _cfg;

    public PipeServerHostedService(
        ILogger<PipeServerHostedService> log,
        IWatchdogService watchdog,
        IVpnAdapter vpn,
        AppConfig cfg)
    {
        _log = log;
        _watchdog = watchdog;
        _vpn = vpn;
        _cfg = cfg;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _log.LogInformation("IPC pipe server starting. PipeName={PipeName}", IpcConstants.PipeName);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // 允许普通用户（UI）连接该管道 / Allow normal users (UI) to connect
                var ps = CreatePipeSecurity();

                await using var server = NamedPipeServerStreamAcl.Create(
                    IpcConstants.PipeName,
                    PipeDirection.InOut,
                    NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Message,
                    PipeOptions.Asynchronous,
                    0,
                    0,
                    ps);

                server.ReadMode = PipeTransmissionMode.Message;

                await server.WaitForConnectionAsync(stoppingToken);

                var response = await HandleOneClientAsync(server, stoppingToken);

                var json = JsonSerializer.Serialize(response);
                var bytes = Encoding.UTF8.GetBytes(json);

                await server.WriteAsync(bytes, stoppingToken);
                await server.FlushAsync(stoppingToken);

                // Disconnect and wait for next connection
                server.Disconnect();
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "IPC server loop error.");
                await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
            }
        }
    }

    private static PipeSecurity CreatePipeSecurity()
    {
        // Allow: BUILTIN\Users read/write to pipe
        var ps = new PipeSecurity();

        var usersSid = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
        ps.AddAccessRule(new PipeAccessRule(usersSid, PipeAccessRights.ReadWrite, AccessControlType.Allow));

        var adminsSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        ps.AddAccessRule(new PipeAccessRule(adminsSid, PipeAccessRights.FullControl, AccessControlType.Allow));

        var systemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        ps.AddAccessRule(new PipeAccessRule(systemSid, PipeAccessRights.FullControl, AccessControlType.Allow));

        return ps;
    }

    private async Task<IpcResponse> HandleOneClientAsync(Stream stream, CancellationToken ct)
    {    
        using var ms = new MemoryStream();
        var buffer = new byte[4096];

        // MVP：使用 Message 模式读取完整消息
        // MVP: read full message in Message mode
        int read;
        do
        {
            read = await stream.ReadAsync(buffer, ct);
            if (read > 0)
            {
                ms.Write(buffer, 0, read);
                if (ms.Length > 1024 * 1024) // 1MB guard
                    return new IpcResponse(false, "Request too large", null);
            }

            if (stream is NamedPipeServerStream ps && ps.IsMessageComplete)
                break;
        }
        while (read > 0);

        var reqJson = Encoding.UTF8.GetString(ms.ToArray());
        if (string.IsNullOrWhiteSpace(reqJson))
            return new IpcResponse(false, "Empty request", null);

        IpcRequest? req;
        try
        {
            req = JsonSerializer.Deserialize<IpcRequest>(reqJson);
        }
        catch (Exception ex)
        {
            return new IpcResponse(false, "Invalid JSON: " + ex.Message, null);
        }

        if (req is null)
            return new IpcResponse(false, "Invalid request", null);

        try
        {
            switch (req.Type)
            {
                case IpcRequestType.GetSnapshot:
                    return new IpcResponse(true, null, _watchdog.GetSnapshot());

                case IpcRequestType.Pause:
                    if (req.DurationMinutes.HasValue && req.DurationMinutes.Value > 0 && _watchdog is WatchdogService wd)
                    {
                        await wd.PauseForAsync(TimeSpan.FromMinutes(req.DurationMinutes.Value), req.Reason ?? "Paused by UI", ct);
                    }
                    else
                    {
                        await _watchdog.SetManualPauseAsync(true, req.Reason ?? "Paused by UI", ct);
                    }
                    return new IpcResponse(true, null, _watchdog.GetSnapshot());

                case IpcRequestType.Resume:
                    // Resume: exit pause, then attempt one connect (MVP)
                    await _watchdog.SetManualPauseAsync(false, null, ct);
                    await _watchdog.TriggerReconnectAsync(req.Reason ?? "Resume + connect", ct);
                    return new IpcResponse(true, null, _watchdog.GetSnapshot());

                case IpcRequestType.TriggerReconnect:
                    // If paused, forbid connect; user should Resume.
                    if (_watchdog.GetSnapshot().State == WatchdogState.Paused)
                        return new IpcResponse(false, "Paused: please Resume first", _watchdog.GetSnapshot());

                    await _watchdog.TriggerReconnectAsync(req.Reason ?? "Triggered by UI", ct);
                    return new IpcResponse(true, null, _watchdog.GetSnapshot());

                case IpcRequestType.Disconnect:
                    // 安全：断开属于强动作，先暂停看门狗，再断开。
                    // Safety: disconnect is destructive; pause watchdog first.
                    await _watchdog.SetManualPauseAsync(true, req.Reason ?? "Disconnected by UI", ct);
                    await _vpn.DisconnectAsync(_cfg.VpnEntryName, ct);
                    return new IpcResponse(true, null, _watchdog.GetSnapshot());

                default:
                    return new IpcResponse(false, "Unknown request type", null);
            }
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "IPC request failed. Type={Type}", req.Type);
            return new IpcResponse(false, ex.Message, _watchdog.GetSnapshot());
        }
    }
}
