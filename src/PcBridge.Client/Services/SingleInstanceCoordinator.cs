using PcBridge.Client.Distribution;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace PcBridge.Client.Services;

public sealed class SingleInstanceCoordinator : IDisposable
{
    private readonly Semaphore _instanceLease;
    private readonly EventWaitHandle _restoreSignal;
    private readonly EventWaitHandle _stopSignal = new(false, EventResetMode.ManualReset);
    private Task? _listener;
    private bool _disposed;

    public SingleInstanceCoordinator(string instanceKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(instanceKey);
        var objectSuffix = Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(instanceKey)))[..32];
        _instanceLease = new Semaphore(
            1,
            1,
            $@"Local\PCBridge.Instance.{objectSuffix}");
        _restoreSignal = new EventWaitHandle(
            false,
            EventResetMode.AutoReset,
            $@"Local\PCBridge.Restore.{objectSuffix}");
        IsPrimary = _instanceLease.WaitOne(0);
    }

    public bool IsPrimary { get; }

    public static string CreateInstanceKey(
        AppDistributionKind distribution,
        string baseDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseDirectory);
        var normalized = Path.GetFullPath(baseDirectory)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .ToUpperInvariant();
        return $"{distribution}:{normalized}";
    }

    public void StartListening(Action restorePrimaryWindow)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(restorePrimaryWindow);
        if (!IsPrimary)
        {
            throw new InvalidOperationException("기본 실행 인스턴스만 복원 신호를 받을 수 있습니다.");
        }
        if (_listener is not null)
        {
            return;
        }

        _listener = Task.Run(() =>
        {
            var handles = new WaitHandle[] { _restoreSignal, _stopSignal };
            while (WaitHandle.WaitAny(handles) == 0)
            {
                try
                {
                    restorePrimaryWindow();
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
            }
        });
    }

    public void SignalPrimary()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _restoreSignal.Set();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _stopSignal.Set();
        try
        {
            _listener?.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException exception) when (
            exception.InnerExceptions.All(item => item is ObjectDisposedException))
        {
            // Application shutdown can dispose the signal while the listener exits.
        }
        if (IsPrimary)
        {
            _instanceLease.Release();
        }
        _stopSignal.Dispose();
        _restoreSignal.Dispose();
        _instanceLease.Dispose();
    }
}
