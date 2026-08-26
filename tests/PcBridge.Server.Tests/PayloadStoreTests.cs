using PcBridge.Server.Storage;

namespace PcBridge.Server.Tests;

public sealed class PayloadStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "pcbridge-server-tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task Append_resumes_only_from_the_current_confirmed_offset()
    {
        var store = new PayloadStore(_root);
        var id = Guid.NewGuid();

        var firstOffset = await store.AppendAsync(id, new MemoryStream("hello "u8.ToArray()), 0);
        var secondOffset = await store.AppendAsync(id, new MemoryStream("world"u8.ToArray()), firstOffset);
        await using var content = await store.OpenReadAsync(id, 0);
        using var reader = new StreamReader(content);

        Assert.Equal(6, firstOffset);
        Assert.Equal(11, secondOffset);
        Assert.Equal("hello world", await reader.ReadToEndAsync());
    }

    [Fact]
    public async Task Append_rejects_a_mismatched_resume_offset_without_modifying_the_payload()
    {
        var store = new PayloadStore(_root);
        var id = Guid.NewGuid();
        await store.AppendAsync(id, new MemoryStream("hello"u8.ToArray()), 0);

        await Assert.ThrowsAsync<PayloadOffsetException>(() =>
            store.AppendAsync(id, new MemoryStream("world"u8.ToArray()), 3));

        Assert.Equal(5, await store.GetOffsetAsync(id));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
