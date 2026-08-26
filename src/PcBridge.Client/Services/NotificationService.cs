using System.Drawing;
using System.Media;
using Forms = System.Windows.Forms;

namespace PcBridge.Client.Services;

public enum BridgeNotificationKind { Request, Accepted, Completed, Error, Info }

public sealed class NotificationService : IDisposable
{
    private bool _disposed;
    private Forms.ContextMenuStrip? _trayMenu;
    private readonly Icon _trayIcon;
    private readonly Forms.NotifyIcon _icon;

    public NotificationService()
    {
        _trayIcon = BridgeIconLoader.Load();
        _icon = new Forms.NotifyIcon
        {
            Icon = _trayIcon,
            Text = "PC Bridge",
            Visible = true
        };
    }

    public bool SoundsEnabled { get; set; } = true;

    public void ConfigureWindowTray(Action openWindow, Action exitApplication)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(openWindow);
        ArgumentNullException.ThrowIfNull(exitApplication);
        if (_trayMenu is not null) return;

        var openItem = new Forms.ToolStripMenuItem("PC Bridge 열기");
        openItem.Click += (_, _) => openWindow();
        var exitItem = new Forms.ToolStripMenuItem("종료");
        exitItem.Click += (_, _) => exitApplication();
        _trayMenu = new Forms.ContextMenuStrip();
        _trayMenu.Items.Add(openItem);
        _trayMenu.Items.Add(new Forms.ToolStripSeparator());
        _trayMenu.Items.Add(exitItem);
        _icon.ContextMenuStrip = _trayMenu;
        _icon.DoubleClick += (_, _) => openWindow();
    }

    public void Show(string title, string message, BridgeNotificationKind kind)
    {
        if (SoundsEnabled)
        {
            var sound = kind switch
            {
                BridgeNotificationKind.Request => SystemSounds.Asterisk,
                BridgeNotificationKind.Accepted => SystemSounds.Exclamation,
                BridgeNotificationKind.Completed => SystemSounds.Beep,
                BridgeNotificationKind.Error => SystemSounds.Hand,
                _ => null
            };
            sound?.Play();
        }

        _icon.BalloonTipTitle = title;
        _icon.BalloonTipText = message;
        _icon.BalloonTipIcon = kind == BridgeNotificationKind.Error ? Forms.ToolTipIcon.Error : Forms.ToolTipIcon.Info;
        _icon.ShowBalloonTip(4000);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _icon.Visible = false;
        _trayMenu?.Dispose();
        _trayMenu = null;
        _icon.Dispose();
        _trayIcon.Dispose();
    }
}
