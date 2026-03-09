using System.Windows;
using System.Windows.Threading;
using VpnWatchdog.App.ViewModels;

namespace VpnWatchdog.App;

/// <summary>
/// 主窗口 / Main window
/// </summary>
public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly DispatcherTimer _timer;

    public MainWindow(MainViewModel vm)
    {
        InitializeComponent();

        _vm = vm;
        DataContext = _vm;

        // 每秒刷新一次快照（IPC 拉取）
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += async (_, _) => await _vm.RefreshFromServiceAsync();
        _timer.Start();

        Loaded += async (_, _) =>
        {
            // 打开 UI 时同时启动 Service（并由 Service 自动连接 VPN + 开看门狗）
            await ServiceControl.TryStartServiceAsync();

            await _vm.InitializeAsync();

            // 如果凭据不存在，提示用户输入（用于开机无人登录也能自动连接）
            if (!VpnWatchdog.Shared.CredentialStore.TryLoad(out _))
            {
                var dlg = new VpnSecretsWindow();
                dlg.Owner = this;
                dlg.ShowDialog();
            }

            // 启动 UI 本地指标：公网IP/国家、总吞吐
            await UiMetrics.StartAsync(_vm);

            // 等待服务/IPC 就绪后再拉取
            await Task.Delay(800);
            await _vm.RefreshFromServiceAsync();
        };
    }

    protected override async void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        // 关闭 UI 时同时停止 Windows Service（通过计划任务，避免 UAC）
        await ServiceControl.TryStopServiceAsync();
        base.OnClosing(e);
    }
}
