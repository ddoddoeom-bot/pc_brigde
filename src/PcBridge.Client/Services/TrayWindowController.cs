using PcBridge.Client.Distribution;
using System.Windows;

namespace PcBridge.Client.Services;

public sealed class TrayWindowController : IDisposable
{
    private readonly Window _window;
    private readonly AppDistributionKind _distribution;
    private bool _disposed;

    public TrayWindowController(
        Window window,
        NotificationService notifications,
        AppDistributionKind distribution)
    {
        _window = window ?? throw new ArgumentNullException(nameof(window));
        ArgumentNullException.ThrowIfNull(notifications);
        _distribution = distribution;

        if (_distribution != AppDistributionKind.Installed) return;
        _window.StateChanged += Window_StateChanged;
        notifications.ConfigureWindowTray(Restore, Exit);
    }

    public static bool ShouldHideToTray(AppDistributionKind distribution, WindowState state) =>
        distribution == AppDistributionKind.Installed && state == WindowState.Minimized;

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
