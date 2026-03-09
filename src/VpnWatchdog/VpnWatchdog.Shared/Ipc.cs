using System.Text.Json.Serialization;

namespace VpnWatchdog.Shared;

/// <summary>
/// IPC 请求类型 / IPC request type
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum IpcRequestType
{
    GetSnapshot = 0,
    Pause = 1,
    Resume = 2,
    TriggerReconnect = 3,
    Disconnect = 4,
}

/// <summary>
/// IPC 请求 / IPC request
/// </summary>
public sealed record IpcRequest(
    IpcRequestType Type,
    string? Reason = null,
    int? DurationMinutes = null);

/// <summary>
/// IPC 响应 / IPC response
/// </summary>
public sealed record IpcResponse(
    bool Ok,
    string? Error,
    WatchdogSnapshot? Snapshot);

/// <summary>
/// 命名管道约定 / Named pipe conventions
/// </summary>
public static class IpcConstants
{
    /// <summary>
    /// 命名管道名（本机） / Pipe name (local machine)
    /// </summary>
    public const string PipeName = "VpnWatchdogPipe";
}
