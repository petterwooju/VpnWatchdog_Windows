using System.IO;
using System.Windows;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using Serilog.Events;
using VpnWatchdog.App.Hosting;
using VpnWatchdog.App.ViewModels;
using VpnWatchdog.Core;
using VpnWatchdog.Infrastructure;
using VpnWatchdog.Shared;

namespace VpnWatchdog.App;

/// <summary>
/// WPF App + Generic Host 入口 / WPF App entry with Generic Host
/// </summary>
public partial class App : Application
{
    private IHost? _host;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var baseDir = AppContext.BaseDirectory;

        // UI 日志放到 ProgramData，避免 Program Files 权限问题
        // Put UI logs under ProgramData to avoid Program Files permission issues
        var programDataRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "VpnWatchdog");
        var logDir = Path.Combine(programDataRoot, "logs");
        Directory.CreateDirectory(logDir);

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Debug()
            .MinimumLevel.Override("Microsoft", LogEventLevel.Information)
            .Enrich.FromLogContext()
            .WriteTo.File(
                Path.Combine(logDir, "app-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14,
                shared: true,
                flushToDiskInterval: TimeSpan.FromSeconds(1))
            .CreateLogger();

        _host = Host.CreateDefaultBuilder(e.Args)
            .UseSerilog()
            .ConfigureAppConfiguration(cfg =>
            {
                cfg.SetBasePath(baseDir);
                cfg.AddJsonFile("appsettings.json", optional: true, reloadOnChange: true);
            })
            .ConfigureServices((ctx, services) =>
            {
                var appCfg = ctx.Configuration.Get<AppConfig>() ?? new AppConfig();
                services.AddSingleton(appCfg);

                services.AddSingleton<IVpnAdapter, RasdialVpnAdapter>();
                services.AddSingleton<INetworkProbe, TcpNetworkProbe>();
                services.AddSingleton<IWatchdogService, WatchdogService>();

                services.AddSingleton<AutoStartManager>();
                services.AddSingleton<Ipc.PipeClient>();
                services.AddSingleton<MainViewModel>();
                services.AddSingleton<MainWindow>();
            })
            .Build();

        await _host.StartAsync();

        // 启动看门狗
        var watchdog = _host.GetRequiredService<IWatchdogService>();
        await watchdog.StartAsync(CancellationToken.None);

        var mainWindow = _host.GetRequiredService<MainWindow>();
        mainWindow.Show();
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        try
        {
            if (_host is not null)
            {
                var watchdog = _host.GetRequiredService<IWatchdogService>();
                await watchdog.StopAsync(CancellationToken.None);

                await _host.StopAsync(TimeSpan.FromSeconds(5));
                _host.Dispose();
            }
        }
        catch
        {
            // ignore
        }
        finally
        {
            Log.CloseAndFlush();
        }

        base.OnExit(e);
    }
}
