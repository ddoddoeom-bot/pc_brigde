using PcBridge.Client.Services;

namespace PcBridge.Client.Tests;

public sealed class FatalErrorGateTests
{
    [Fact]
    public void TryEnter_succeeds_only_once()
    {
        var gate = new FatalErrorGate();

        Assert.True(gate.TryEnter());
        Assert.False(gate.TryEnter());
    }

    [Fact]
    public void Concurrent_calls_have_exactly_one_winner()
    {
        var gate = new FatalErrorGate();

        var winners = Enumerable.Range(0, 64)
            .AsParallel()
            .Count(_ => gate.TryEnter());

        Assert.Equal(1, winners);
    }
}
