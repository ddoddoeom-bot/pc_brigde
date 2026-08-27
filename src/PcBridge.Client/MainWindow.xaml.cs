using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Navigation;
using PcBridge.Client.ViewModels;
using PcBridge.Client.Distribution;
using PcBridge.Client.Services;
using FileOpenDialog = Microsoft.Win32.OpenFileDialog;
using FolderOpenDialog = Microsoft.Win32.OpenFolderDialog;
using WpfMessageBox = System.Windows.MessageBox;

namespace PcBridge.Client;

public partial class MainWindow : Window
{
    private const string DeveloperEmail = "ddoddoeom@gmail.com";
    private readonly NotificationService _notifications;
    private readonly MainViewModel _viewModel;
    private readonly TrayWindowController _trayWindow;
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
            Title = "보낼 파일 선택",
            Multiselect = true,
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) == true) SetSelectedPaths(dialog.FileNames);
    }

    private void SelectFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new FolderOpenDialog { Title = "보낼 폴더 선택", Multiselect = false };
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
            WpfMessageBox.Show(this, "보낼 파일이나 폴더를 먼저 선택하세요.", "파일 선택", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        await _viewModel.SendFilesAsync(_selectedPaths);
        if (string.IsNullOrWhiteSpace(_viewModel.ErrorMessage))
        {
            _selectedPaths.Clear();
            SelectedFilesText.Text = "여기로 파일을 끌어오거나 찾아보기로 선택하세요.";
            SelectedBundleBadge.Visibility = Visibility.Collapsed;
        }
    }

    private void CancelTransfer_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: TransferItemViewModel item }) return;
        var result = WpfMessageBox.Show(this,
            $"{item.FileName} 전송을 취소할까요?\n받던 임시 파일은 이어받기를 위해 보존됩니다.",
            "전송 취소", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (result == MessageBoxResult.Yes && _viewModel.CancelTransferCommand.CanExecute(item))
            _viewModel.CancelTransferCommand.Execute(item);
    }

    private async void DeleteAllHistory_Click(object sender, RoutedEventArgs e)
    {
        var result = WpfMessageBox.Show(this,
            "이 PC의 전송 기록을 모두 삭제할까요?\n다운로드된 실제 파일은 삭제되지 않습니다.",
            "전체 기록 삭제", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (result == MessageBoxResult.Yes) await _viewModel.DeleteAllHistoryAsync();
    }

    private async void LeaveSpace_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: ConnectionSpaceViewModel space }) return;
        var result = WpfMessageBox.Show(this,
            $"{space.Name}에서 나갈까요?\n다른 연결 공간과 전송 기록은 유지됩니다.",
            "연결 공간 나가기", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (result == MessageBoxResult.Yes) await _viewModel.LeaveJoinedSpaceAsync(space);
    }

    private async void RemoveGuest_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: ConnectionSpaceMemberViewModel member }) return;
        var result = WpfMessageBox.Show(this,
            $"{member.DisplayName}의 내 연결 공간 참여를 해제할까요?\n다른 연결 공간 관계는 유지됩니다.",
            "게스트 참여 해제", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (result == MessageBoxResult.Yes) await _viewModel.RemoveOwnedSpaceGuestAsync(member);
    }

    private async void ResetDevice_Click(object sender, RoutedEventArgs e)
    {
        var result = WpfMessageBox.Show(this,
            "이 PC의 인증키, 연결 목록, 설정을 초기화할까요?\n다운로드 폴더의 실제 파일은 유지됩니다.",
            "이 PC 초기화", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (result == MessageBoxResult.Yes) await _viewModel.ResetPortableDeviceAsync();
    }

    private void SetSelectedPaths(IEnumerable<string> paths)
    {
        _selectedPaths.Clear();
        _selectedPaths.AddRange(paths.Where(path => File.Exists(path) || Directory.Exists(path)).Distinct(StringComparer.OrdinalIgnoreCase));
        SelectedFilesText.Text = _selectedPaths.Count switch
        {
            0 => "선택된 파일이 없습니다.",
            1 => _selectedPaths[0],
            _ => $"{Path.GetFileName(_selectedPaths[0])} 외 {_selectedPaths.Count - 1}개 항목"
        };
        var createsArchive = _selectedPaths.Count > 1 ||
            (_selectedPaths.Count == 1 && Directory.Exists(_selectedPaths[0]));
        SelectedBundleBadge.Visibility = createsArchive ? Visibility.Visible : Visibility.Collapsed;
        if (createsArchive)
        {
            var itemKind = _selectedPaths.All(File.Exists) ? "파일" : "항목";
            SelectedBundleText.Text = $"{_selectedPaths.Count:N0}개 {itemKind} · ZIP 묶음";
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
            WpfMessageBox.Show(this, $"메일 프로그램을 열 수 없습니다.\n{DeveloperEmail}",
                "개발자 피드백", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        e.Handled = true;
    }

    private void CopyDeveloperEmail_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Windows.Clipboard.SetText(DeveloperEmail);
            WpfMessageBox.Show(this, "개발자 이메일 주소를 복사했습니다.",
                "개발자 피드백", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception)
        {
            WpfMessageBox.Show(this, $"이메일 주소를 복사하지 못했습니다.\n{DeveloperEmail}",
                "개발자 피드백", MessageBoxButton.OK, MessageBoxImage.Warning);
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
        Close();
    }
}
