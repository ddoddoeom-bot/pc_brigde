using System.Windows;
using System.Windows.Threading;
using PcBridge.Client.Services;
using PcBridge.Client.Distribution;
using PcBridge.Client.Localization;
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
            var localization = LocalizationService.Current;
            var message = logSaved
                ? localization["FatalErrorLogSaved"]
                : localization["FatalErrorNoLog"];
            System.Windows.MessageBox.Show(
                message,
                localization["FatalErrorTitle"],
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

        WriteCrashLog(eventArgs.ExceptionObject as Exception ?? new Exception("Unhandled non-Exception object"));
    }

    private static bool WriteCrashLog(Exception exception)
    {
        try
        {
            var hostKey = new WindowsHostKeyProvider().GetCurrentHostKey();
            var logDirectory = RuntimePathProvider.Create(hostKey).LogsDirectory;
            return CrashDiagnosticWriter.TryWrite(logDirectory, exception);
        }
        catch
        {
            // Logging must never hide the original failure.
            return false;
        }
    }
}
