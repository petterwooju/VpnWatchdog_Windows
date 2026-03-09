using System;
using System.IO;

namespace VpnWatchdog.Service.Storage;

/// <summary>
/// 服务端文件路径约定（ProgramData）
/// Service-side paths (ProgramData)
/// </summary>
public static class ServicePaths
{
    /// <summary>
    /// 根目录：C:\ProgramData\VpnWatchdog
    /// Root: C:\ProgramData\VpnWatchdog
    /// </summary>
    public static string RootDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "VpnWatchdog");

    /// <summary>
    /// 日志目录 / Logs dir
    /// </summary>
    public static string LogsDir => Path.Combine(RootDir, "logs");

    /// <summary>
    /// 配置文件路径 / Config file path
    /// </summary>
    public static string ConfigPath => Path.Combine(RootDir, "config.json");
}
