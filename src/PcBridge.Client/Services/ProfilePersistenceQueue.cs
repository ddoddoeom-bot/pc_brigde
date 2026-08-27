using PcBridge.Core.Security;

namespace PcBridge.Client.Services;

public sealed class ProfilePersistenceQueue(
    Func<PortableProfile, CancellationToken, Task> persist)
{
    private readonly Func<PortableProfile, CancellationToken, Task> _persist =
        persist ?? throw new ArgumentNullException(nameof(persist));
    private readonly object _sync = new();
    private Task _tail = Task.CompletedTask;

    public Task EnqueueAsync(
        PortableProfile profile,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        lock (_sync)
        {
            var write = PersistAfterAsync(_tail, profile, ct);
            _tail = ObserveForQueueAsync(write);
            return write;
        }
    }

    public Task FlushAsync()
    {
        lock (_sync)
        {
            return _tail;
        }
    }

    private async Task PersistAfterAsync(
        Task predecessor,
        PortableProfile profile,
        CancellationToken ct)
    {
        await predecessor;
        await _persist(profile, ct);
    }

    private static async Task ObserveForQueueAsync(Task write)
    {
        try
        {
            await write;
        }
        catch
        {
            // The caller observes each write. The queue must continue so a later
            // profile snapshot can repair a transient persistence failure.
        }
    }
}
