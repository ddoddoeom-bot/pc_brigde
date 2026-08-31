namespace PcBridge.Client.P2p;

public sealed class PairingAttemptLimiter(
    TimeProvider timeProvider,
    int maximumAttempts = 5,
    TimeSpan? window = null)
{
    private readonly Queue<DateTimeOffset> _attempts = [];
    private readonly TimeSpan _window = window ?? TimeSpan.FromMinutes(10);

    public void RecordAttempt()
    {
        var now = timeProvider.GetUtcNow();
        while (_attempts.TryPeek(out var oldest) && now - oldest >= _window)
            _attempts.Dequeue();
        if (_attempts.Count >= maximumAttempts)
        {
            var remaining = _window - (now - _attempts.Peek());
            var minutes = Math.Max(1, (int)Math.Ceiling(remaining.TotalMinutes));
            throw new InvalidOperationException(
                $"연결 코드 입력을 너무 많이 시도했습니다. {minutes}분 후 다시 시도하세요.");
        }
        _attempts.Enqueue(now);
    }

    public void Reset() => _attempts.Clear();
}
