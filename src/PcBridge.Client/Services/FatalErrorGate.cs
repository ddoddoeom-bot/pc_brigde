namespace PcBridge.Client.Services;

public sealed class FatalErrorGate
{
    private int _entered;

    public bool TryEnter() => Interlocked.Exchange(ref _entered, 1) == 0;
}
