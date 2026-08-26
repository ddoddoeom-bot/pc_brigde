using System.Collections.Concurrent;

namespace PcBridge.Server.Storage;

public sealed class PayloadOffsetException(long expected, long actual)
    : Exception($"이어받기 위치가 일치하지 않습니다. 서버 {expected}, 요청 {actual}")
{
    public long Expected { get; } = expected;
    public long Actual { get; } = actual;
}

public sealed class PayloadStore
{
    private readonly string _root;
    private readonly ConcurrentDictionary<Guid, SemaphoreSlim> _locks = new();

    public PayloadStore(string root)
    {
        _root = Path.GetFullPath(root);
        Directory.CreateDirectory(_root);
    }

    public Task<long> GetOffsetAsync(Guid transferId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = GetPath(transferId);
        return Task.FromResult(File.Exists(path) ? new FileInfo(path).Length : 0L);
    }

    public async Task<long> AppendAsync(Guid transferId, Stream source, long requestedOffset, CancellationToken cancellationToken = default)
    {
        var gate = _locks.GetOrAdd(transferId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            var path = GetPath(transferId);
            await using var destination = new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read, 128 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (destination.Length != requestedOffset)
            {
                throw new PayloadOffsetException(destination.Length, requestedOffset);
            }

            destination.Position = requestedOffset;
            await source.CopyToAsync(destination, 128 * 1024, cancellationToken);
            await destination.FlushAsync(cancellationToken);
            return destination.Length;
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<FileStream> OpenReadAsync(Guid transferId, long offset, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var stream = new FileStream(GetPath(transferId), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 128 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (offset < 0 || offset > stream.Length)
        {
            await stream.DisposeAsync();
            throw new PayloadOffsetException(stream.Length, offset);
        }

        stream.Position = offset;
        return stream;
    }

    public async Task DeleteAsync(Guid transferId)
    {
        var gate = _locks.GetOrAdd(transferId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync();
        try
        {
            var path = GetPath(transferId);
            if (File.Exists(path)) File.Delete(path);
        }
        finally
        {
            gate.Release();
        }
    }

    private string GetPath(Guid transferId) => Path.Combine(_root, transferId.ToString("N") + ".payload");
}
