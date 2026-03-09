using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using VpnWatchdog.Shared;

namespace VpnWatchdog.App.Ipc;

/// <summary>
/// Named Pipe IPC Client（MVP：请求-响应，Message 模式）
/// Named Pipe IPC client (MVP: request/response, message mode)
/// </summary>
public sealed class PipeClient
{
    public async Task<IpcResponse> SendAsync(IpcRequest request, CancellationToken ct)
    {
        try
        {
            await using var client = new NamedPipeClientStream(
                ".",
                IpcConstants.PipeName,
                PipeDirection.InOut,
                PipeOptions.Asynchronous);

            await client.ConnectAsync(2000, ct);
            client.ReadMode = PipeTransmissionMode.Message;

        // Write request
        var reqJson = JsonSerializer.Serialize(request);
        var reqBytes = Encoding.UTF8.GetBytes(reqJson);
        await client.WriteAsync(reqBytes, ct);
        await client.FlushAsync(ct);

        // Read response message
        using var ms = new MemoryStream();
        var buffer = new byte[4096];

        int read;
        do
        {
            read = await client.ReadAsync(buffer, ct);
            if (read > 0)
                ms.Write(buffer, 0, read);

            if (client.IsMessageComplete)
                break;
        }
        while (read > 0);

        var respJson = Encoding.UTF8.GetString(ms.ToArray());
        if (string.IsNullOrWhiteSpace(respJson))
            return new IpcResponse(false, "Empty response", null);

        try
        {
            return JsonSerializer.Deserialize<IpcResponse>(respJson) ?? new IpcResponse(false, "Invalid response", null);
        }
        catch (Exception ex)
        {
            return new IpcResponse(false, "Invalid JSON response: " + ex.Message, null);
        }
        }
        catch (UnauthorizedAccessException ex)
        {
            return new IpcResponse(false, "Pipe access denied: " + ex.Message, null);
        }
        catch (TimeoutException ex)
        {
            return new IpcResponse(false, "Pipe connect timeout: " + ex.Message, null);
        }
        catch (Exception ex)
        {
            return new IpcResponse(false, "Pipe error: " + ex.Message, null);
        }
    }
}
