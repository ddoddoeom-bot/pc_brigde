using PcBridge.Core.Transfer;

namespace PcBridge.Core.Tests;

public sealed class TransferMathTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "pcbridge-transfer-tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void RateEstimator_reports_speed_and_eta_after_two_real_samples()
    {
        var estimator = new TransferRateEstimator(200);
        var started = new DateTimeOffset(2026, 8, 21, 8, 0, 0, TimeSpan.Zero);

        estimator.AddSample(0, started);
        var first = estimator.Snapshot;
        estimator.AddSample(100, started.AddSeconds(10));
        var second = estimator.Snapshot;

        Assert.Null(first.Eta);
        Assert.Equal(10, second.BytesPerSecond, precision: 2);
        Assert.Equal(TimeSpan.FromSeconds(10), second.Eta);
        Assert.Equal(50, second.Percent, precision: 2);
    }

    [Fact]
    public void RateEstimator_treats_a_zero_byte_payload_as_complete()
    {
        var estimator = new TransferRateEstimator(0);

        estimator.AddSample(0, DateTimeOffset.UtcNow);

        Assert.Equal(0, estimator.Snapshot.BytesTransferred);
        Assert.Equal(0, estimator.Snapshot.TotalBytes);
        Assert.Equal(100, estimator.Snapshot.Percent);
        Assert.Equal(TimeSpan.Zero, estimator.Snapshot.Eta);
    }

    [Fact]
    public void GetAvailablePath_never_silently_overwrites_an_existing_download()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, "수업자료.zip"), "existing");
        File.WriteAllText(Path.Combine(_root, "수업자료 (1).zip"), "existing");

        var available = TransferFilePolicy.GetAvailablePath(_root, "수업자료.zip");

        Assert.Equal(Path.Combine(_root, "수업자료 (2).zip"), available);
    }

    [Fact]
    public void ValidateFileSystem_rejects_files_over_four_gibibytes_on_fat32()
    {
        var error = TransferFilePolicy.ValidateFileSystem("FAT32", 4L * 1024 * 1024 * 1024 + 1);

        Assert.NotNull(error);
        Assert.Contains("exFAT", error, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("../stolen.txt")]
    [InlineData("folder/file.txt")]
    [InlineData("folder\\file.txt")]
    [InlineData("CON")]
    [InlineData("nul.txt")]
    [InlineData("report.txt:secret")]
    [InlineData("trailing. ")]
    public void Received_filename_rejects_paths_reserved_names_and_ntfs_streams(string requestedName)
    {
        Assert.Throws<InvalidDataException>(() =>
            TransferFilePolicy.ValidateReceivedFileName(requestedName));
    }

    [Fact]
    public void Received_filename_rejects_names_over_240_characters()
    {
        var requestedName = new string('a', 237) + ".zip";

        Assert.Throws<InvalidDataException>(() =>
            TransferFilePolicy.ValidateReceivedFileName(requestedName));
    }

    [Fact]
    public void Received_filename_preserves_a_valid_korean_payload_name()
    {
        Assert.Equal(
            "수업자료 묶음.zip",
            TransferFilePolicy.ValidateReceivedFileName("수업자료 묶음.zip"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
