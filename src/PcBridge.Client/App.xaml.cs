using System.IO;
using System.Windows;
using System.Windows.Threading;
using PcBridge.Client.Services;
using PcBridge.Client.Distribution;
using PcBridge.Core.Portable;

namespace PcBridge.Client;

public partial class App : System.Windows.Application
{
    private readonly FatalErrorGate _fatalErrorGate = new();
    private SingleInstanceCoordinator? _singleInstance;

    public App()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        var instanceKey = SingleInstanceCoordinator.CreateInstanceKey(
            DistributionMode.Current,
            AppContext.BaseDirectory);
        var coordinator = new SingleInstanceCoordinator(instanceKey);
        if (!coordinator.IsPrimary)
        {
            coordinator.SignalPrimary();
            coordinator.Dispose();
            Shutdown();
            return;
        }

        _singleInstance = coordinator;
        base.OnStartup(e);
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            if (MainWindow is not MainWindow window || _singleInstance is null) return;
            _singleInstance.StartListening(() =>
            {
                if (Dispatcher.HasShutdownStarted) return;
                Dispatcher.BeginInvoke(new Action(window.RestoreFromTray));
            });
        }));
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _singleInstance?.Dispose();
        _singleInstance = null;
        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs eventArgs)
    {
        eventArgs.Handled = true;
        if (!_fatalErrorGate.TryEnter()) return;

        var logSaved = WriteCrashLog(eventArgs.Exception);
        try
        {
            var message = logSaved
                ? "PC Bridge에서 복구할 수 없는 오류가 발생했습니다. .pcbridge/logs 폴더에 진단 기록을 남겼습니다."
                : "PC Bridge에서 복구할 수 없는 오류가 발생했습니다. 진단 기록은 저장하지 못했습니다.";
            System.Windows.MessageBox.Show(
                message,
                "PC Bridge 오류",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            Shutdown(-1);
        }
    }

    private void OnDomainUnhandledException(object? sender, UnhandledExceptionEventArgs eventArgs)
    {
        if (!_fatalErrorGate.TryEnter()) return;

        WriteCrashLog(eventArgs.ExceptionObject as Exception ?? new Exception("알 수 없는 종료 오류"));
    }

    private static bool WriteCrashLog(Exception exception)
    {
        try
        {
            var hostKey = new WindowsHostKeyProvider().GetCurrentHostKey();
            var logDirectory = RuntimePathProvider.Create(hostKey).LogsDirectory;
            Directory.CreateDirectory(logDirectory);
            var logPath = Path.Combine(logDirectory, $"crash-{DateTime.Now:yyyyMMdd}.log");
            File.AppendAllText(logPath, $"[{DateTimeOffset.Now:O}] {exception}\n\n");
            return true;
        }
        catch
        {
            // Logging must never hide the original failure.
            return false;
        }
    }
}
