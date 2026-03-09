using System.IO;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using Serilog.Events;
using VpnWatchdog.Core;
using VpnWatchdog.Infrastructure;
using VpnWatchdog.Shared;
using VpnWatchdog.Service.Storage;

namespace VpnWatchdog.Service;

public static class Program
{
    public static async Task Main(string[] args)
    {
        var baseDir = AppContext.BaseDirectory;

        // 日志/配置放到 ProgramData，避免 Program Files 权限问题
        // Put logs/config under ProgramData to avoid Program Files permission issues
        Directory.CreateDirectory(Storage.ServicePaths.RootDir);
        Directory.CreateDirectory(Storage.ServicePaths.LogsDir);

        var logDir = Storage.ServicePaths.LogsDir;

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Debug()
            .MinimumLevel.Override("Microsoft", LogEventLevel.Information)
            .Enrich.FromLogContext()
            .WriteTo.File(
                Path.Combine(logDir, "service-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14,
                shared: true,
                flushToDiskInterval: TimeSpan.FromSeconds(1))
            .CreateLogger();

        try
        {
            var builder = Host.CreateDefaultBuilder(args)
                .UseWindowsService(options =>
                {
                    // Windows 服务名（显示名在安装时决定）
                    options.ServiceName = "VpnWatchdog";
                })
                .UseSerilog()
                .ConfigureAppConfiguration(cfg =>
                {
                    // Service 不再依赖输出目录的 appsettings.json
                    // Service does not rely on appsettings.json under output dir
                    cfg.SetBasePath(baseDir);
                })
                .ConfigureServices((ctx, services) =>
                {
                    services.AddSingleton<Storage.ConfigStore>();

                    // 从 ProgramData 读取/初始化配置
                    using var sp = services.BuildServiceProvider();
                    var store = sp.GetRequiredService<Storage.ConfigStore>();
                    var appCfg = store.LoadOrCreateDefault();
                    services.AddSingleton(appCfg);

                    services.AddSingleton<IVpnAdapter, RasdialVpnAdapter>();
                    services.AddSingleton<INetworkProbe, TcpNetworkProbe>();
                    services.AddSingleton<IWatchdogService, WatchdogService>();

                    services.AddHostedService<WatchdogHostedService>();
                    services.AddHostedService<Ipc.PipeServerHostedService>();
                });

            var host = builder.Build();
            await host.RunAsync();
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Service terminated unexpectedly");
        }
        finally
        {
            Log.CloseAndFlush();
        }
    }
}
