using PcBridge.Client.P2p;

namespace PcBridge.Client.Tests;

public sealed class PairingAttemptLimiterTests
{
    [Fact]
    public void Sixth_attempt_is_blocked_until_the_ten_minute_window_expires()
    {
        var time = new MutableTimeProvider(DateTimeOffset.Parse("2026-08-31T01:00:00Z"));
        var limiter = new PairingAttemptLimiter(time, 5, TimeSpan.FromMinutes(10));

        for (var attempt = 0; attempt < 5; attempt++)
            limiter.RecordAttempt();

        var error = Assert.Throws<InvalidOperationException>(() => limiter.RecordAttempt());
        Assert.Contains("10분", error.Message, StringComparison.Ordinal);

        time.Advance(TimeSpan.FromMinutes(10));
        limiter.RecordAttempt();
    }

    [Fact]
    public void Successful_pairing_resets_attempt_history()
    {
        var limiter = new PairingAttemptLimiter(TimeProvider.System, 2, TimeSpan.FromMinutes(10));
        limiter.RecordAttempt();
        limiter.RecordAttempt();

        limiter.Reset();

        limiter.RecordAttempt();
    }

    private sealed class MutableTimeProvider(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan duration) => _now += duration;
    }
}
