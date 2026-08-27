namespace PcBridge.Client.P2p;

public sealed class P2pRuntimeController : IAsyncDisposable
{
    private readonly IAsyncDisposable _transfers;
    private readonly IAsyncDisposable _session;
    private readonly object _disposeSync = new();
    private Task? _disposeTask;

    public P2pRuntimeController(
        IAsyncDisposable transfers,
        IAsyncDisposable session)
    {
        _transfers = transfers ?? throw new ArgumentNullException(nameof(transfers));
        _session = session ?? throw new ArgumentNullException(nameof(session));
    }

    public ValueTask DisposeAsync()
    {
        lock (_disposeSync)
        {
            return new ValueTask(_disposeTask ??= DisposeCoreAsync());
        }
    }

    private async Task DisposeCoreAsync()
    {
        await _transfers.DisposeAsync();
        await _session.DisposeAsync();
    }
}
