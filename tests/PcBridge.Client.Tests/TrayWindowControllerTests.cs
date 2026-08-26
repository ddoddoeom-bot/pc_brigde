using PcBridge.Client.Distribution;
using PcBridge.Client.Services;
using System.Windows;

namespace PcBridge.Client.Tests;

public sealed class TrayWindowControllerTests
{
    [Theory]
    [InlineData(AppDistributionKind.Installed, WindowState.Minimized, true)]
    [InlineData(AppDistributionKind.Installed, WindowState.Normal, false)]
    [InlineData(AppDistributionKind.Portable, WindowState.Minimized, false)]
    public void Only_an_installed_minimized_window_is_hidden_to_tray(
        AppDistributionKind distribution,
        WindowState state,
        bool expected)
    {
        Assert.Equal(expected, TrayWindowController.ShouldHideToTray(distribution, state));
    }
}
