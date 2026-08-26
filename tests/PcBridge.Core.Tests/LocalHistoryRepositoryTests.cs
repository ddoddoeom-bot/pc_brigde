using PcBridge.Core.P2p;
using PcBridge.Core.Portable;

namespace PcBridge.Core.Tests;

public sealed class LocalHistoryRepositoryTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(), "pcbridge-tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task Repository_delete_all_preserves_downloads()
    {
        var paths = PortablePaths.Create(_root);
        var repository = new LocalHistoryRepository(paths.HistoryFile);
        await repository.AppendAsync(Entry("file.txt"));
        var downloaded = Path.Combine(paths.DownloadDirectory, "file.txt");
        await File.WriteAllTextAsync(downloaded, "content");

        Assert.Single(await repository.LoadAsync());
        await repository.DeleteAllAsync();

        Assert.Empty(await repository.LoadAsync());
        Assert.True(File.Exists(downloaded));
    }

    [Fact]
    public async Task Repository_stores_only_a_payload_name_not_an_absolute_source_path()
    {
        var paths = PortablePaths.Create(_root);
        var repository = new LocalHistoryRepository(paths.HistoryFile);

        await repository.AppendAsync(Entry(@"C:\private\lesson.txt"));

        var saved = Assert.Single(await repository.LoadAsync());
        Assert.Equal("lesson.txt", saved.PayloadName);
        Assert.DoesNotContain("private", await File.ReadAllTextAsync(paths.HistoryFile), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Repository_reports_malformed_history_instead_of_silently_erasing_it()
    {
        var paths = PortablePaths.Create(_root);
        await File.WriteAllTextAsync(paths.HistoryFile, "{not-json");
        var repository = new LocalHistoryRepository(paths.HistoryFile);

        var error = await Assert.ThrowsAsync<InvalidDataException>(() => repository.LoadAsync());

        Assert.Equal("로컬 히스토리 파일을 읽을 수 없습니다.", error.Message);
        Assert.Equal("{not-json", await File.ReadAllTextAsync(paths.HistoryFile));
    }

    [Fact]
    public async Task Repository_round_trips_connection_space_context()
    {
        var paths = PortablePaths.Create(_root);
        var repository = new LocalHistoryRepository(paths.HistoryFile);
        var spaceId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        var entry = Entry("space-file.txt") with
        {
            SpaceId = spaceId,
            SpaceName = "노트북 연결 공간"
        };

        await repository.AppendAsync(entry);
        var saved = Assert.Single(await repository.LoadAsync());

        Assert.Equal(spaceId, saved.SpaceId);
        Assert.Equal("노트북 연결 공간", saved.SpaceName);
    }

    [Fact]
    public async Task Repository_round_trips_the_number_of_files_in_a_zip_bundle()
    {
        var paths = PortablePaths.Create(_root);
        var repository = new LocalHistoryRepository(paths.HistoryFile);
        var entry = Entry("수업자료.zip");
        var fileCount = typeof(LocalHistoryEntry).GetProperty("FileCount");

        Assert.NotNull(fileCount);
        fileCount.SetValue(entry, 3);
        await repository.AppendAsync(entry);

        var saved = Assert.Single(await repository.LoadAsync());
        Assert.Equal(3, fileCount.GetValue(saved));
    }

    [Fact]
    public async Task Repository_loads_version_one_history_without_space_fields()
    {
        var paths = PortablePaths.Create(_root);
        var transferId = Guid.Parse("0c4a54ab-d950-434a-9210-e72f066cfc27");
        var peerId = Guid.Parse("dc55a465-5112-479f-b515-d43a4df4b008");
        var json = $$"""
        {
          "Version": 1,
          "Entries": [
            {
              "TransferId": "{{transferId}}",
              "PeerDeviceId": "{{peerId}}",
              "PeerDisplayName": "학원 PC",
              "PayloadName": "old.txt",
              "TotalBytes": 7,
              "Sha256": "{{new string('B', 64)}}",
              "Direction": "Send",
              "Status": "Completed",
              "StartedAtUtc": "2026-08-21T12:00:00+00:00",
              "AcceptedAtUtc": "2026-08-21T12:00:01+00:00",
              "CompletedAtUtc": "2026-08-21T12:00:02+00:00"
            }
          ]
        }
        """;
        await File.WriteAllTextAsync(paths.HistoryFile, json);
        var repository = new LocalHistoryRepository(paths.HistoryFile);

        var saved = Assert.Single(await repository.LoadAsync());

        Assert.Equal("old.txt", saved.PayloadName);
        Assert.Equal(1, saved.FileCount);
        Assert.Null(saved.SpaceId);
        Assert.Null(saved.SpaceName);
    }

    private static LocalHistoryEntry Entry(string payloadName) => new(
        Guid.Parse("0c4a54ab-d950-434a-9210-e72f066cfc27"),
        Guid.Parse("dc55a465-5112-479f-b515-d43a4df4b008"),
        "학원 PC",
        payloadName,
        7,
        new string('B', 64),
        "Send",
        "Completed",
        DateTimeOffset.Parse("2026-08-21T12:00:00Z"),
        DateTimeOffset.Parse("2026-08-21T12:00:01Z"),
        DateTimeOffset.Parse("2026-08-21T12:00:02Z"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }
}
