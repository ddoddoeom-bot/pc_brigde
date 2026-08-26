using PcBridge.Client.Distribution;
using System.Windows;

namespace PcBridge.Client.Services;

public sealed class TrayWindowController : IDisposable
{
    private readonly Window _window;
    private readonly NotificationService _notifications;
    private readonly AppDistributionKind _distribution;
    private bool _disposed;
    private bool _minimizeNoticeShown;

    public TrayWindowController(
        Window window,
        NotificationService notifications,
        AppDistributionKind distribution)
    {
        _window = window ?? throw new ArgumentNullException(nameof(window));
        ArgumentNullException.ThrowIfNull(notifications);
        _notifications = notifications;
        _distribution = distribution;

        _window.StateChanged += Window_StateChanged;
        notifications.ConfigureWindowTray(Restore, Exit);
    }

    public static bool ShouldHideToTray(AppDistributionKind distribution, WindowState state) =>
        state == WindowState.Minimized;

    public void Minimize() => _window.WindowState = WindowState.Minimized;

    public void Restore()
    {
        if (_disposed) return;
        _window.Dispatcher.Invoke(() =>
        {
            _window.ShowInTaskbar = true;
            _window.Show();
            _window.WindowState = WindowState.Normal;
            _window.Activate();
        });
    }

    private void Window_StateChanged(object? sender, EventArgs e)
    {
        if (!ShouldHideToTray(_distribution, _window.WindowState)) return;
        _window.ShowInTaskbar = false;
        _window.Hide();
        if (_minimizeNoticeShown) return;
        _minimizeNoticeShown = true;
        _notifications.Show(
            "PC Bridge가 트레이에서 실행 중입니다.",
            "트레이 아이콘을 두 번 누르면 창을 다시 열 수 있습니다.",
            BridgeNotificationKind.Info);
    }

    private void Exit()
    {
        if (_disposed) return;
        _window.Dispatcher.Invoke(_window.Close);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _window.StateChanged -= Window_StateChanged;
    }
}
