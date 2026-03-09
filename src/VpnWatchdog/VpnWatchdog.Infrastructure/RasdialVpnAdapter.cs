using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Logging;
using VpnWatchdog.Core;
using VpnWatchdog.Shared;

namespace VpnWatchdog.Infrastructure;

/// <summary>
/// 基于 rasdial 的 VPN 适配器（01.lynx）
/// Rasdial-based VPN adapter (for entry like 01.lynx)
/// </summary>
public sealed class RasdialVpnAdapter : IVpnAdapter
{
    private readonly ILogger<RasdialVpnAdapter> _log;

    public RasdialVpnAdapter(ILogger<RasdialVpnAdapter> log)
    {
        _log = log;
    }

    public async Task<VpnStatus> GetStatusAsync(string vpnEntryName, CancellationToken ct)
    {
        // 简化实现：调用 `rasdial` 无参数会列出当前连接；我们用输出中是否包含 entryName 来粗略判断。
        // Simplified: call `rasdial` without args and check output contains entry name.
        var (code, output) = await RunAsync("rasdial", "", ct);
        var text = output.Trim();

        VpnLinkState state = VpnLinkState.Unknown;
        if (code == 0)
        {
            if (text.Contains(vpnEntryName, StringComparison.OrdinalIgnoreCase))
                state = VpnLinkState.Connected;
            else
                state = VpnLinkState.Disconnected;
        }

        return new VpnStatus(state, null, null, DateTimeOffset.UtcNow);
    }

    public async Task ConnectAsync(string vpnEntryName, CancellationToken ct)
    {
        // 优先：如果存在 DPAPI(机器级)保存的凭据，就用 rasdial <entry> <user> <pass>
        // Prefer: if DPAPI(LocalMachine) secrets exist, use rasdial <entry> <user> <pass>
        if (VpnWatchdog.Shared.CredentialStore.TryLoad(out var secrets)
            && string.Equals(secrets.VpnEntryName, vpnEntryName, StringComparison.OrdinalIgnoreCase)
            && VpnWatchdog.Shared.CredentialStore.TryGetPassword(secrets, out var pwd))
        {
            var argsWithCred = $"\"{vpnEntryName}\" \"{secrets.Username}\" \"{pwd}\"";
            var (code2, output2) = await RunAsync("rasdial", argsWithCred, ct);

            if (code2 != 0)
            {
                // 703：需要交互信息（开机/登录初期可能出现），视为可重试的临时状态
                // 703: needs user interaction; treat as transient/retryable
                if (code2 == 703)
                {
                    _log.LogWarning("rasdial connect(with-cred) transient 703. Output={Output}", output2);
                    throw new InvalidOperationException($"rasdial transient (code={code2}): {output2}");
                }

                _log.LogError("rasdial connect(with-cred) failed. ExitCode={ExitCode} Output={Output}", code2, output2);
                throw new InvalidOperationException($"rasdial connect failed (code={code2}): {output2}");
            }

            _log.LogInformation("rasdial connect success (with-cred). Entry={Entry}", vpnEntryName);
            return;
        }

        // 回退：不带凭据（依赖系统已保存凭据/需要交互时可能报 703）
        // Fallback: no credentials (may fail with 703 if interaction required)
        var args = $"\"{vpnEntryName}\"";
        var (code, output) = await RunAsync("rasdial", args, ct);

        if (code != 0)
        {
            if (code == 703)
            {
                _log.LogWarning("rasdial connect transient 703. Output={Output}", output);
                throw new InvalidOperationException($"rasdial transient (code={code}): {output}");
            }

            _log.LogError("rasdial connect failed. ExitCode={ExitCode} Output={Output}", code, output);
            throw new InvalidOperationException($"rasdial connect failed (code={code}): {output}");
        }

        _log.LogInformation("rasdial connect success. Entry={Entry}", vpnEntryName);
    }

    public async Task DisconnectAsync(string vpnEntryName, CancellationToken ct)
    {
        var args = $"\"{vpnEntryName}\" /disconnect";
        var (code, output) = await RunAsync("rasdial", args, ct);

        // rasdial /disconnect 在未连接时也可能返回非 0，MVP 不强制失败。
        // rasdial /disconnect may return non-0 when already disconnected; do not hard-fail in MVP.
        if (code != 0)
        {
            _log.LogWarning("rasdial disconnect returned non-zero. ExitCode={ExitCode} Output={Output}", code, output);
        }
        else
        {
            _log.LogInformation("rasdial disconnect issued. Entry={Entry}", vpnEntryName);
        }
    }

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
