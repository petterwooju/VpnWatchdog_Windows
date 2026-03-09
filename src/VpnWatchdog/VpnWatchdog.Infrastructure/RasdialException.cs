namespace VpnWatchdog.Infrastructure;

/// <summary>
/// rasdial 失败异常（包含错误码）/ rasdial failure exception (with error code)
/// </summary>
public sealed class RasdialException : Exception
{
    public int ExitCode { get; }

    public RasdialException(int exitCode, string message)
        : base(message)
    {
        ExitCode = exitCode;
    }
}
