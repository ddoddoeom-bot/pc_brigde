using PcBridge.Client;
using PcBridge.Client.P2p;
using PcBridge.Client.ViewModels;
using PcBridge.Core.Security;
using System.Reflection;

namespace PcBridge.UiHarness;

public static class Program
{
    [STAThread]
    public static void Main()
    {
        var app = new System.Windows.Application();
        app.Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary
        {
            Source = new Uri("/PCBridge;component/Styles/Theme.xaml", UriKind.Relative)
        });
        var window = new MainWindow { Title = "PC Bridge UI QA · 시안 1" };
        var viewModel = GetViewModel(window);
        SetPrivateProperty(viewModel, nameof(MainViewModel.HasVault), true);
        SetPrivateProperty(viewModel, nameof(MainViewModel.IsUnlocked), true);

        viewModel.Devices.Add(Device("집 PC", "HOME-PC", true, true, "집 연결 공간"));
        viewModel.Devices.Add(Device("와이프 PC", "WIFE-PC", true, true, "가족 연결 공간"));
        viewModel.Devices.Add(Device("학원 PC", "ACADEMY-PC", true, false, "학원 연결 공간"));
        viewModel.Devices.Add(Device("백업 PC", "BACKUP-PC", false, false, "백업 연결 공간"));

        app.Run(window);
    }

    private static MainViewModel GetViewModel(MainWindow window) =>
        (MainViewModel)(typeof(MainWindow)
            .GetField("_viewModel", BindingFlags.Instance | BindingFlags.NonPublic)?
            .GetValue(window)
            ?? throw new InvalidOperationException("MainWindow ViewModel을 찾을 수 없습니다."));

    private static void SetPrivateProperty(MainViewModel viewModel, string name, bool value) =>
        typeof(MainViewModel)
            .GetProperty(name, BindingFlags.Instance | BindingFlags.Public)?
            .SetValue(viewModel, value);

    private static DeviceSelectionViewModel Device(
        string displayName,
        string hostName,
        bool online,
        bool selected,
        string spaceName)
    {
        var deviceId = Guid.NewGuid();
        var peer = new TrustedPeerProfile(
            deviceId,
            displayName,
            hostName,
            $"public-key-{deviceId:N}",
            $"peer-{deviceId:N}",
            [new ConnectionSpaceRelation(Guid.NewGuid(), spaceName, deviceId)]);
        var device = new DeviceSelectionViewModel(peer);
        if (online) device.ApplyPresence(PeerPresenceState.Online, null);
        device.IsSelected = selected;
        return device;
    }
}
