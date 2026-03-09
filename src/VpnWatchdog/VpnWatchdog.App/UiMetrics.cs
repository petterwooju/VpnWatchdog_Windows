using System.Net.Http;
using System.Net.NetworkInformation;
using System.Text.Json;
using System.Windows.Threading;
using VpnWatchdog.App.ViewModels;

namespace VpnWatchdog.App;

/// <summary>
/// UI 本地指标（全机吞吐 + 公网 IP/国家）
/// Local UI metrics (total throughput + public IP/country)
/// </summary>
public static class UiMetrics
{
    private static DispatcherTimer? _netTimer;
    private static long _lastRx;
    private static long _lastTx;

    public static async Task StartAsync(MainViewModel vm)
    {
        StartThroughput(vm);
        await RefreshPublicIpAsync(vm);

        // 每 10 分钟刷新一次公网 IP
        _ = Task.Run(async () =>
        {
            while (true)
            {
                await Task.Delay(TimeSpan.FromMinutes(10));
                await RefreshPublicIpAsync(vm);
            }
        });
    }

    private static void StartThroughput(MainViewModel vm)
    {
        // 初始化基线
        (_lastRx, _lastTx) = ReadTotalBytes();

        _netTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _netTimer.Tick += (_, _) =>
        {
            var (rx, tx) = ReadTotalBytes();
            var drx = Math.Max(0, rx - _lastRx);
            var dtx = Math.Max(0, tx - _lastTx);
            _lastRx = rx;
            _lastTx = tx;

            vm.DownloadSpeed = FormatRate(drx) + "/s";
            vm.UploadSpeed = FormatRate(dtx) + "/s";
        };
        _netTimer.Start();
    }

    private static (long rx, long tx) ReadTotalBytes()
    {
        long rx = 0;
        long tx = 0;

        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            // 过滤掉 down/loopback
            if (ni.OperationalStatus != OperationalStatus.Up) continue;
            if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;

            try
            {
                var stats = ni.GetIPv4Statistics();
                rx += stats.BytesReceived;
                tx += stats.BytesSent;
            }
            catch
            {
                // ignore per-interface errors
            }
        }

        return (rx, tx);
    }

    private static string FormatRate(long bytesPerSec)
    {
        double v = bytesPerSec;
        string unit = "B";

        if (v >= 1024) { v /= 1024; unit = "KB"; }
        if (v >= 1024) { v /= 1024; unit = "MB"; }
        if (v >= 1024) { v /= 1024; unit = "GB"; }

        return $"{v:0.##} {unit}";
    }

    private static async Task RefreshPublicIpAsync(MainViewModel vm)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };

            // Step 1: get public IP (simple, no JS challenge)
            // Example: {"ip":"1.2.3.4"}
            var ipJson = await http.GetStringAsync("https://api.ipify.org?format=json");
            using var ipDoc = JsonDocument.Parse(ipJson);
            var ip = ipDoc.RootElement.TryGetProperty("ip", out var ipEl) ? (ipEl.GetString() ?? "") : "";
            vm.PublicIp = ip;

            if (string.IsNullOrWhiteSpace(ip)) return;

            // Step 2: geo info (no JS challenge)
            // ip-api.com: { country, countryCode, city, isp }
            var geoJson = await http.GetStringAsync($"http://ip-api.com/json/{ip}?fields=status,country,countryCode,city,isp,message");
            using var geoDoc = JsonDocument.Parse(geoJson);

            var status = geoDoc.RootElement.TryGetProperty("status", out var st) ? st.GetString() : null;
            if (!string.Equals(status, "success", StringComparison.OrdinalIgnoreCase))
                return;

            var countryName = geoDoc.RootElement.TryGetProperty("country", out var cn) ? cn.GetString() ?? "" : "";
            var countryCode = geoDoc.RootElement.TryGetProperty("countryCode", out var cc) ? cc.GetString() ?? "" : "";
            vm.Country = string.IsNullOrWhiteSpace(countryCode) ? countryName : $"{countryName} ({countryCode})";

            vm.City = geoDoc.RootElement.TryGetProperty("city", out var city) ? city.GetString() ?? "" : "";
            vm.Isp = geoDoc.RootElement.TryGetProperty("isp", out var isp) ? isp.GetString() ?? "" : "";
        }
        catch
        {
            // best-effort
        }
    }
}
