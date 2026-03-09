using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using VpnWatchdog.Shared;

namespace VpnWatchdog.Service.Storage;

/// <summary>
/// 配置读写（JSON，存放于 ProgramData）
/// Config store (JSON, under ProgramData)
/// </summary>
public sealed class ConfigStore
{
    private readonly ILogger<ConfigStore> _log;

    public ConfigStore(ILogger<ConfigStore> log)
    {
        _log = log;
    }

    /// <summary>
    /// 读取配置；若不存在则创建默认配置
    /// Load config; create default if missing
    /// </summary>
    public AppConfig LoadOrCreateDefault()
    {
        Directory.CreateDirectory(ServicePaths.RootDir);

        if (!File.Exists(ServicePaths.ConfigPath))
        {
            var cfg = new AppConfig();
            Save(cfg);
            _log.LogInformation("Config not found. Created default at {Path}", ServicePaths.ConfigPath);
            return cfg;
        }

        try
        {
            var json = File.ReadAllText(ServicePaths.ConfigPath);
            var cfg = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions()) ?? new AppConfig();
            return cfg;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Failed to read config. Falling back to default.");
            return new AppConfig();
        }
    }

    public void Save(AppConfig cfg)
    {
        Directory.CreateDirectory(ServicePaths.RootDir);
        var json = JsonSerializer.Serialize(cfg, JsonOptions());
        File.WriteAllText(ServicePaths.ConfigPath, json);
    }

    private static JsonSerializerOptions JsonOptions()
        => new()
        {
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        };
}
