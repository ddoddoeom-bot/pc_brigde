using System.Text.Json;

namespace PcBridge.Core.P2p;

public sealed record LocalHistoryEntry(
    Guid TransferId,
    Guid PeerDeviceId,
    string PeerDisplayName,
    string PayloadName,
    long TotalBytes,
    string Sha256,
    string Direction,
    string Status,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset? AcceptedAtUtc,
    DateTimeOffset? CompletedAtUtc)
{
    public Guid? SpaceId { get; init; }
    public string? SpaceName { get; init; }
    public int FileCount { get; init; } = 1;
}

public sealed class LocalHistoryRepository
{
    private const int CurrentVersion = 2;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _path;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public LocalHistoryRepository(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
    }

    public async Task<IReadOnlyList<LocalHistoryEntry>> LoadAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            return await LoadCoreAsync(ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task AppendAsync(LocalHistoryEntry entry, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        await _gate.WaitAsync(ct);
        try
        {
            var entries = (await LoadCoreAsync(ct)).ToList();
            entries.RemoveAll(item => item.TransferId == entry.TransferId);
            entries.Add(entry with { PayloadName = GetPayloadName(entry.PayloadName) });
            await WriteCoreAsync(entries, ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task DeleteAllAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            await WriteCoreAsync([], ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<IReadOnlyList<LocalHistoryEntry>> LoadCoreAsync(CancellationToken ct)
    {
        if (!File.Exists(_path)) return [];
        try
        {
            await using var stream = new FileStream(
                _path, FileMode.Open, FileAccess.Read, FileShare.Read,
                32 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            var envelope = await JsonSerializer.DeserializeAsync<HistoryEnvelope>(stream, JsonOptions, ct);
            if (envelope is null || envelope.Version is < 1 or > CurrentVersion || envelope.Entries is null)
                throw new InvalidDataException("로컬 히스토리 파일을 읽을 수 없습니다.");
            return envelope.Entries;
        }
        catch (InvalidDataException)
        {
            throw;
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            throw new InvalidDataException("로컬 히스토리 파일을 읽을 수 없습니다.", exception);
        }
    }

    private async Task WriteCoreAsync(IReadOnlyList<LocalHistoryEntry> entries, CancellationToken ct)
    {
        var temporaryPath = _path + ".new";
        await using (var stream = new FileStream(
            temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None,
            32 * 1024, FileOptions.Asynchronous | FileOptions.WriteThrough))
        {
            await JsonSerializer.SerializeAsync(
                stream, new HistoryEnvelope(CurrentVersion, entries), JsonOptions, ct);
            await stream.FlushAsync(ct);
        }

        File.Move(temporaryPath, _path, overwrite: true);
    }

    private static string GetPayloadName(string path)
    {
        var normalized = (path ?? string.Empty).Replace('\\', '/').TrimEnd('/');
        var separator = normalized.LastIndexOf('/');
        var name = separator >= 0 ? normalized[(separator + 1)..] : normalized;
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("파일 이름이 비어 있습니다.", nameof(path));
        return name;
    }

    private sealed record HistoryEnvelope(int Version, IReadOnlyList<LocalHistoryEntry> Entries);
}
