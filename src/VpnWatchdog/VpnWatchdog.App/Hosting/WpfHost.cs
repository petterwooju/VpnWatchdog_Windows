using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace VpnWatchdog.App.Hosting;

/// <summary>
/// 让 WPF 可以用 Generic Host（DI/Logging）
/// Enable WPF to use .NET Generic Host (DI/Logging)
/// </summary>
public static class WpfHost
{
    public static T GetRequiredService<T>(this IHost host) where T : notnull
        => host.Services.GetRequiredService<T>();
}
