using PcBridge.Client.Services;
using PcBridge.Core.Portable;
using System.IO.Compression;
using System.Security.Cryptography;

namespace PcBridge.Client.Tests;

public sealed class PayloadPreparerTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        $"pcbridge-payload-tests-{Guid.NewGuid():N}");

    [Fact]
    public async Task One_file_is_sent_without_creating_an_archive()
    {
        var paths = PortablePaths.Create(_root);
        var source = Path.Combine(_root, "수업자료.txt");
        await File.WriteAllTextAsync(source, "직접 전송 자료");
        var preparer = new PayloadPreparer(paths);

        var payload = await preparer.PrepareAsync([source]);

        Assert.Equal(Path.GetFullPath(source), payload.Path);
        Assert.False(payload.IsTemporary);
        Assert.Equal("수업자료.txt", payload.Manifest.PayloadName);
        Assert.Equal(new FileInfo(source).Length, payload.Manifest.TotalBytes);
        Assert.Equal(await Sha256Async(source), payload.Manifest.Sha256);
    }

    [Fact]
    public async Task Empty_file_is_a_valid_direct_payload()
    {
        var paths = PortablePaths.Create(_root);
        var source = Path.Combine(_root, "empty.txt");
        await File.WriteAllBytesAsync(source, []);
        var preparer = new PayloadPreparer(paths);

        var payload = await preparer.PrepareAsync([source]);

        Assert.Equal(0, payload.Manifest.TotalBytes);
        Assert.Equal(Convert.ToHexString(SHA256.HashData([])), payload.Manifest.Sha256);
        Assert.Single(payload.Manifest.Files);
    }

    [Fact]
    public async Task Multiple_files_are_placed_in_one_zip_with_a_matching_hash()
    {
        var paths = PortablePaths.Create(_root);
        var first = Path.Combine(_root, "첫째.txt");
        var second = Path.Combine(_root, "둘째.txt");
        await File.WriteAllTextAsync(first, "one");
        await File.WriteAllTextAsync(second, "two");
        var preparer = new PayloadPreparer(paths);

        var payload = await preparer.PrepareAsync([first, second]);

        Assert.True(payload.IsTemporary);
        Assert.EndsWith(".zip", payload.Path, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("첫째.zip", payload.Manifest.PayloadName);
        Assert.DoesNotContain("보낼파일-", payload.Manifest.PayloadName, StringComparison.Ordinal);
        Assert.Equal(await Sha256Async(payload.Path), payload.Manifest.Sha256);
        using var archive = ZipFile.OpenRead(payload.Path);
        Assert.Equal(["둘째.txt", "첫째.txt"], archive.Entries.Select(entry => entry.FullName).Order().ToArray());
    }

    [Fact]
    public async Task Folder_archive_preserves_the_root_and_relative_paths()
    {
        var paths = PortablePaths.Create(_root);
        var folder = Path.Combine(_root, "강의자료.v1");
        Directory.CreateDirectory(Path.Combine(folder, "1주차"));
        await File.WriteAllTextAsync(Path.Combine(folder, "안내.txt"), "guide");
        await File.WriteAllTextAsync(Path.Combine(folder, "1주차", "문제.txt"), "quiz");
        var preparer = new PayloadPreparer(paths);

        var payload = await preparer.PrepareAsync([folder]);

        Assert.Equal("강의자료.v1.zip", payload.Manifest.PayloadName);
        using var archive = ZipFile.OpenRead(payload.Path);
        Assert.Equal(
            ["강의자료.v1/1주차/문제.txt", "강의자료.v1/안내.txt"],
            archive.Entries.Select(entry => entry.FullName).Order().ToArray());
        Assert.Equal(2, payload.Manifest.Files.Count);
    }

    [Fact]
    public async Task Empty_folder_is_rejected_and_does_not_leave_a_preparation_zip()
    {
        var paths = PortablePaths.Create(_root);
        var folder = Path.Combine(_root, "빈폴더");
        Directory.CreateDirectory(folder);
        var preparer = new PayloadPreparer(paths);

        await Assert.ThrowsAsync<InvalidDataException>(() => preparer.PrepareAsync([folder]));

        Assert.Empty(Directory.GetFiles(paths.TempDirectory, "*.zip"));
    }

    [Fact]
    public async Task Folder_archive_reports_monotonic_byte_progress_and_finishes_at_100_percent()
    {
        var paths = PortablePaths.Create(_root);
        var folder = Path.Combine(_root, "압축진행자료");
        Directory.CreateDirectory(folder);
        var firstBytes = Enumerable.Range(0, 320 * 1024).Select(index => (byte)(index % 251)).ToArray();
        var secondBytes = Enumerable.Range(0, 192 * 1024).Select(index => (byte)(index % 239)).ToArray();
        await File.WriteAllBytesAsync(Path.Combine(folder, "첫째.bin"), firstBytes);
        await File.WriteAllBytesAsync(Path.Combine(folder, "둘째.bin"), secondBytes);
        var reports = new List<PayloadPreparationProgress>();
        var preparer = new PayloadPreparer(paths);

        await preparer.PrepareAsync([folder], new InlineProgress<PayloadPreparationProgress>(reports.Add));

        var compressionReports = reports
            .Where(report => report.Stage == PayloadPreparationStage.Compressing)
            .ToArray();
        Assert.NotEmpty(compressionReports);
        Assert.Contains(compressionReports, report =>
            report.ProcessedBytes > 0 && report.ProcessedBytes < report.TotalBytes);
        Assert.Equal(
            compressionReports.Select(report => report.ProcessedBytes).Order().ToArray(),
            compressionReports.Select(report => report.ProcessedBytes).ToArray());

        var completed = Assert.Single(reports, report => report.Stage == PayloadPreparationStage.Completed);
        Assert.Equal(100, completed.Percent);
        Assert.Equal(firstBytes.LongLength + secondBytes.LongLength, completed.ProcessedBytes);
        Assert.Equal(2, completed.CompletedFileCount);
        Assert.Equal(2, completed.TotalFileCount);
    }

    [Fact]
    public async Task Many_small_files_do_not_flood_the_ui_progress_queue()
    {
        var paths = PortablePaths.Create(_root);
        var folder = Path.Combine(_root, "많은파일");
        Directory.CreateDirectory(folder);
        for (var index = 0; index < 500; index++)
        {
            await File.WriteAllTextAsync(Path.Combine(folder, $"{index:D4}.txt"), "x");
        }
        var reports = new List<PayloadPreparationProgress>();
        var preparer = new PayloadPreparer(paths);

        var payload = await preparer.PrepareAsync(
            [folder],
            new InlineProgress<PayloadPreparationProgress>(reports.Add));

        Assert.Equal(500, payload.Manifest.Files.Count);
        Assert.InRange(
            reports.Count(report => report.Stage == PayloadPreparationStage.Compressing),
            2,
            50);
        Assert.Equal(100, reports.Last().Percent);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static async Task<string> Sha256Async(string path)
    {
        await using var stream = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream));
    }

    private sealed class InlineProgress<T>(Action<T> callback) : IProgress<T>
    {
        public void Report(T value) => callback(value);
    }
}
