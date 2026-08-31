using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Navigation;
using PcBridge.Client.ViewModels;
using PcBridge.Client.Distribution;
using PcBridge.Client.Localization;
using PcBridge.Client.Services;
using FileOpenDialog = Microsoft.Win32.OpenFileDialog;
using FolderOpenDialog = Microsoft.Win32.OpenFolderDialog;
using FileSaveDialog = Microsoft.Win32.SaveFileDialog;
using WpfMessageBox = System.Windows.MessageBox;

namespace PcBridge.Client;

public partial class MainWindow : Window
{
    private const string DeveloperEmail = "ddoddoeom@gmail.com";
    private readonly NotificationService _notifications;
    private readonly MainViewModel _viewModel;
    private readonly TrayWindowController _trayWindow;
    private readonly ILocalizationService _localization = LocalizationService.Current;
    private readonly List<string> _selectedPaths = [];
    private bool _closingAfterCleanup;
    private bool _cleanupInProgress;

    public MainWindow()
    {
        InitializeComponent();
        Title = DistributionMode.IsInstalled ? "PC Bridge" : "PC Bridge Portable";
        _notifications = new NotificationService();
        _viewModel = new MainViewModel(_notifications);
        _trayWindow = new TrayWindowController(this, _notifications, DistributionMode.Current);
        DataContext = _viewModel;
        SourceInitialized += MainWindow_SourceInitialized;
    }

    private async void MainWindow_SourceInitialized(object? sender, EventArgs e)
    {
        await _viewModel.AttachWindowAsync(new WindowInteropHelper(this).Handle);
    }

    private async void CreateProfile_Click(object sender, RoutedEventArgs e)
    {
        await _viewModel.CreateProfileAsync(SetupDeviceName.Text, SetupPin.Password, SetupPinConfirm.Password);
        if (_viewModel.IsUnlocked)
        {
            SetupPin.Clear();
            SetupPinConfirm.Clear();
        }
    }

    private async void Unlock_Click(object sender, RoutedEventArgs e)
    {
        var pin = UnlockPin.Password;
        UnlockPin.Clear();
        await _viewModel.UnlockAsync(pin);
    }

    private void SetupPinConfirm_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter) CreateProfile_Click(sender, new RoutedEventArgs());
    }

    private void UnlockPin_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Unlock_Click(sender, new RoutedEventArgs());
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        DragMove();
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => _trayWindow.Minimize();

    internal void RestoreFromTray() => _trayWindow.Restore();

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void SelectFiles_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new FileOpenDialog
        {
            Title = _localization["ChooseFilesTitle"],
            Multiselect = true,
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) == true) SetSelectedPaths(dialog.FileNames);
    }

    private void SelectFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new FolderOpenDialog { Title = _localization["ChooseFolderTitle"], Multiselect = false };
        if (dialog.ShowDialog(this) == true) SetSelectedPaths([dialog.FolderName]);
    }

    private void SendDrop_DragOver(object sender, System.Windows.DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop) ? System.Windows.DragDropEffects.Copy : System.Windows.DragDropEffects.None;
        e.Handled = true;
    }

    private void SendDrop_Drop(object sender, System.Windows.DragEventArgs e)
    {
        if (e.Data.GetData(System.Windows.DataFormats.FileDrop) is string[] paths) SetSelectedPaths(paths);
    }

    private async void SendSelected_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedPaths.Count == 0)
        {
            WpfMessageBox.Show(this, _localization["SelectFileFirst"], _localization["FileSelection"], MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        await _viewModel.SendFilesAsync(_selectedPaths);
        if (string.IsNullOrWhiteSpace(_viewModel.ErrorMessage))
        {
            _selectedPaths.Clear();
            SelectedFilesText.Text = _localization["SelectedFilesEmpty"];
            SelectedBundleBadge.Visibility = Visibility.Collapsed;
        }
    }

    private void CancelTransfer_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: TransferItemViewModel item }) return;
        var result = WpfMessageBox.Show(this,
            _localization.Format("CancelTransferPromptFormat", item.FileName),
            _localization["CancelTransfer"], MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (result == MessageBoxResult.Yes && _viewModel.CancelTransferCommand.CanExecute(item))
            _viewModel.CancelTransferCommand.Execute(item);
    }

    private async void DeleteAllHistory_Click(object sender, RoutedEventArgs e)
    {
        var result = WpfMessageBox.Show(this,
            _localization["DeleteHistoryPrompt"],
            _localization["DeleteAllHistory"], MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (result == MessageBoxResult.Yes) await _viewModel.DeleteAllHistoryAsync();
    }

    private async void LeaveSpace_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: ConnectionSpaceViewModel space }) return;
        var result = WpfMessageBox.Show(this,
            _localization.Format("LeaveSpacePromptFormat", space.Name),
            _localization["LeaveSpaceTitle"], MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (result == MessageBoxResult.Yes) await _viewModel.LeaveJoinedSpaceAsync(space);
    }

    private async void RemoveGuest_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: ConnectionSpaceMemberViewModel member }) return;
        var result = WpfMessageBox.Show(this,
            _localization.Format("RemoveGuestPromptFormat", member.DisplayName),
            _localization["RemoveGuestTitle"], MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (result == MessageBoxResult.Yes) await _viewModel.RemoveOwnedSpaceGuestAsync(member);
    }

    private async void ResetDevice_Click(object sender, RoutedEventArgs e)
    {
        var result = WpfMessageBox.Show(this,
            _localization["ResetPrompt"],
            _localization["ResetThisPc"], MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (result == MessageBoxResult.Yes) await _viewModel.ResetPortableDeviceAsync();
    }

    private void SetSelectedPaths(IEnumerable<string> paths)
    {
        _selectedPaths.Clear();
        _selectedPaths.AddRange(paths.Where(path => File.Exists(path) || Directory.Exists(path)).Distinct(StringComparer.OrdinalIgnoreCase));
        SelectedFilesText.Text = _selectedPaths.Count switch
        {
            0 => _localization["NoFilesSelected"],
            1 => _selectedPaths[0],
            _ => _localization.Format("MultipleItemsFormat", Path.GetFileName(_selectedPaths[0]), _selectedPaths.Count - 1)
        };
        var createsArchive = _selectedPaths.Count > 1 ||
            (_selectedPaths.Count == 1 && Directory.Exists(_selectedPaths[0]));
        SelectedBundleBadge.Visibility = createsArchive ? Visibility.Visible : Visibility.Collapsed;
        if (createsArchive)
        {
            var itemKind = _selectedPaths.All(File.Exists) ? _localization["FilesLabel"] : _localization["ItemsLabel"];
            SelectedBundleText.Text = _localization.Format("BundleSelectionFormat", _selectedPaths.Count, itemKind);
        }
    }

    private void DeveloperEmail_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception)
        {
            WpfMessageBox.Show(this, _localization.Format("EmailOpenFailedFormat", DeveloperEmail),
                _localization["DeveloperFeedback"], MessageBoxButton.OK, MessageBoxImage.Information);
        }
        e.Handled = true;
    }

    private void CopyDeveloperEmail_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Windows.Clipboard.SetText(DeveloperEmail);
            WpfMessageBox.Show(this, _localization["EmailCopied"],
                _localization["DeveloperFeedback"], MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception)
        {
            WpfMessageBox.Show(this, _localization.Format("EmailCopyFailedFormat", DeveloperEmail),
                _localization["DeveloperFeedback"], MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async void ExportDiagnostics_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new FileSaveDialog
        {
            Title = _localization["ExportDiagnosticsTitle"],
            Filter = _localization["DiagnosticZipFilter"],
            DefaultExt = ".zip",
            AddExtension = true,
            OverwritePrompt = true,
            FileName = $"PCBridge-diagnostics-{DateTime.Now:yyyyMMdd}.zip"
        };
        if (dialog.ShowDialog(this) != true) return;

        try
        {
            var version = AppVersionInfo.GetVersionNumber(typeof(MainWindow).Assembly) ?? "unknown";
            var count = await DiagnosticExportService.ExportAsync(
                _viewModel.LogsPath,
                dialog.FileName,
                version,
                _viewModel.CultureName);
            WpfMessageBox.Show(
                this,
                _localization.Format("ExportDiagnosticsSuccessFormat", count),
                _localization["DeveloperFeedback"],
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception)
        {
            WpfMessageBox.Show(
                this,
                _localization["ExportDiagnosticsFailed"],
                _localization["DeveloperFeedback"],
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private async void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_closingAfterCleanup)
        {
            _trayWindow.Dispose();
            return;
        }

        e.Cancel = true;
        if (_cleanupInProgress) return;
        _cleanupInProgress = true;
        await _viewModel.DisposeAsync();
        _trayWindow.Dispose();
        _closingAfterCleanup = true;
        _ = Dispatcher.BeginInvoke(Close, System.Windows.Threading.DispatcherPriority.Normal);
    }
}
