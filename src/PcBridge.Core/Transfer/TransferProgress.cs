namespace PcBridge.Core.Transfer;

public sealed record TransferProgress(
    long BytesTransferred,
    long TotalBytes,
    double BytesPerSecond,
    TimeSpan? Eta,
    double Percent);

public sealed class TransferRateEstimator
{
    private readonly long _totalBytes;
    private long? _lastBytes;
    private DateTimeOffset? _lastAt;
    private double _smoothedRate;

    public TransferRateEstimator(long totalBytes)
    {
        if (totalBytes < 0) throw new ArgumentOutOfRangeException(nameof(totalBytes));
        _totalBytes = totalBytes;
        Snapshot = totalBytes == 0
            ? new TransferProgress(0, 0, 0, TimeSpan.Zero, 100)
            : new TransferProgress(0, totalBytes, 0, null, 0);
    }

    public TransferProgress Snapshot { get; private set; }

    public void AddSample(long bytesTransferred, DateTimeOffset at)
    {
        if (_totalBytes == 0)
        {
            Snapshot = new TransferProgress(0, 0, 0, TimeSpan.Zero, 100);
            return;
        }

        bytesTransferred = Math.Clamp(bytesTransferred, 0, _totalBytes);
        if (_lastBytes is not null && _lastAt is not null)
        {
            var elapsed = (at - _lastAt.Value).TotalSeconds;
            var delta = bytesTransferred - _lastBytes.Value;
            if (elapsed > 0 && delta >= 0)
            {
                var currentRate = delta / elapsed;
                _smoothedRate = _smoothedRate <= 0 ? currentRate : (_smoothedRate * 0.7) + (currentRate * 0.3);
            }
        }

        _lastBytes = bytesTransferred;
        _lastAt = at;
        var remaining = _totalBytes - bytesTransferred;
        TimeSpan? eta = _smoothedRate > 0 ? TimeSpan.FromSeconds(remaining / _smoothedRate) : null;
        Snapshot = new TransferProgress(
            bytesTransferred,
            _totalBytes,
            _smoothedRate,
            eta,
            (double)bytesTransferred / _totalBytes * 100);
    }
}
