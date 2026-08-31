using PcBridge.Client;
using PcBridge.Client.Localization;
using PcBridge.Client.P2p;
using PcBridge.Client.ViewModels;
using PcBridge.Core.Security;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace PcBridge.UiHarness;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        var culture = GetOption(args, "--culture") ?? "ko-KR";
        var capturePath = GetOption(args, "--capture");
        var state = (GetOption(args, "--state") ?? "unlocked").ToLowerInvariant();
        var tabIndex = int.TryParse(GetOption(args, "--tab"), out var parsedTab) ? parsedTab : 0;
        var scrollBottom = args.Contains("--scroll-bottom", StringComparer.OrdinalIgnoreCase);
        LocalizationService.Current.SetCulture(culture);
        var app = new System.Windows.Application();
        app.Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary
        {
            Source = new Uri("/PCBridge;component/Styles/Theme.xaml", UriKind.Relative)
        });
        var window = new MainWindow { Title = "PC Bridge UI QA · v1.0" };
        var viewModel = GetViewModel(window);
        var unlocked = state == "unlocked";
        var hasVault = state != "setup";
        SetPrivateProperty(viewModel, nameof(MainViewModel.HasVault), hasVault);
        SetPrivateProperty(viewModel, nameof(MainViewModel.IsUnlocked), unlocked);

        if (unlocked)
        {
            SetPrivateField(viewModel, "_isP2pReady", true);
            SetPrivateProperty(viewModel, nameof(MainViewModel.P2pStatus), LocalizationService.Current["P2pConnected"]);
            SetPrivateProperty(
                viewModel,
                nameof(MainViewModel.StatusMessage),
                LocalizationService.Current.Format("ReadyForTransferFormat", "UI QA PC"));
            viewModel.Devices.Add(Device("집 PC", "HOME-PC", true, true, "집 연결 공간"));
            viewModel.Devices.Add(Device("와이프 PC", "WIFE-PC", true, true, "가족 연결 공간"));
            viewModel.Devices.Add(Device("학원 PC", "ACADEMY-PC", true, false, "학원 연결 공간"));
            viewModel.Devices.Add(Device("백업 PC", "BACKUP-PC", false, false, "백업 연결 공간"));
        }

        window.Loaded += (_, _) => window.Dispatcher.BeginInvoke(() =>
        {
            var tabs = FindVisualChild<TabControl>(window);
            if (tabs is not null && tabIndex >= 0 && tabIndex < tabs.Items.Count)
                tabs.SelectedIndex = tabIndex;
            window.UpdateLayout();
            if (scrollBottom)
            {
                foreach (var scrollViewer in FindVisualChildren<ScrollViewer>(window))
                    scrollViewer.ScrollToEnd();
                window.UpdateLayout();
            }
            if (string.IsNullOrWhiteSpace(capturePath)) return;
            Capture(window, Path.GetFullPath(capturePath));
            window.Close();
        }, DispatcherPriority.ApplicationIdle);
        app.Run(window);
    }

    private static MainViewModel GetViewModel(MainWindow window) =>
        (MainViewModel)(typeof(MainWindow)
            .GetField("_viewModel", BindingFlags.Instance | BindingFlags.NonPublic)?
            .GetValue(window)
            ?? throw new InvalidOperationException("MainWindow ViewModel을 찾을 수 없습니다."));

    private static void SetPrivateProperty(MainViewModel viewModel, string name, object value) =>
        typeof(MainViewModel)
            .GetProperty(name, BindingFlags.Instance | BindingFlags.Public)?
            .SetValue(viewModel, value);

    private static void SetPrivateField(MainViewModel viewModel, string name, object value) =>
        typeof(MainViewModel)
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)?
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

    private static string? GetOption(string[] args, string name)
    {
        var index = Array.FindIndex(args, value => string.Equals(value, name, StringComparison.OrdinalIgnoreCase));
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if (child is T match) return match;
            if (FindVisualChild<T>(child) is { } nested) return nested;
        }
        return null;
    }

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if (child is T match) yield return match;
            foreach (var nested in FindVisualChildren<T>(child)) yield return nested;
        }
    }

    private static void Capture(FrameworkElement window, string path)
    {
        const int canvasWidth = 1366;
        const int canvasHeight = 900;
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(Brushes.White, null, new Rect(0, 0, canvasWidth, canvasHeight));
            var offset = new Point(
                Math.Max(0, (canvasWidth - window.ActualWidth) / 2),
                Math.Max(0, (canvasHeight - window.ActualHeight) / 2));
            var brush = new VisualBrush(window) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top };
            context.DrawRectangle(brush, null, new Rect(offset, new Size(window.ActualWidth, window.ActualHeight)));
        }
        var bitmap = new RenderTargetBitmap(canvasWidth, canvasHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}
