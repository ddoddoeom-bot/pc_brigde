using PcBridge.Client.Services;
using System.IO.Compression;

namespace PcBridge.Client.Tests;

public sealed class DiagnosticExportServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        $"pcbridge-diagnostic-export-{Guid.NewGuid():N}");

    [Fact]
    public async Task Export_includes_only_bounded_schema_one_logs_and_non_identifying_product_info()
    {
        var logs = Path.Combine(_root, "logs", "private-host-id");
        Directory.CreateDirectory(logs);
        var safeLog = Path.Combine(logs, "crash-20260831-100000-000-safe.log");
        await File.WriteAllTextAsync(safeLog, "PC Bridge crash diagnostic\nSchema: 1\nException[0]:\n  Type: System.IOException\n");
        await File.WriteAllTextAsync(
            Path.Combine(logs, "crash-legacy.log"),
            "PIN 12345678 C:\\Users\\Alice\\secret.txt FILE-CONTENT");
        for (var index = 0; index < 6; index++)
        {
            await File.WriteAllTextAsync(
                Path.Combine(logs, $"crash-99991231-23595{index}-legacy.log"),
                "legacy exception message");
        }
        await File.WriteAllTextAsync(
            Path.Combine(logs, "crash-too-large.log"),
            "PC Bridge crash diagnostic\nSchema: 1\n" + new string('x', CrashDiagnosticWriter.MaximumLogBytes));
        var output = Path.Combine(_root, "PCBridge-diagnostics.zip");

        var count = await DiagnosticExportService.ExportAsync(
            logs,
            output,
            "1.0.0",
            "en-US",
            DateTimeOffset.Parse("2026-08-31T10:30:00Z"));

        Assert.Equal(1, count);
        using var archive = ZipFile.OpenRead(output);
        Assert.Equal([Path.GetFileName(safeLog), "diagnostic-info.txt"], archive.Entries.Select(entry => entry.FullName).Order().ToArray());
        var allText = string.Join('\n', archive.Entries.Select(ReadEntry));
        Assert.Contains("Version: 1.0.0", allText, StringComparison.Ordinal);
        Assert.Contains("Culture: en-US", allText, StringComparison.Ordinal);
        Assert.DoesNotContain("private-host-id", allText, StringComparison.Ordinal);
        Assert.DoesNotContain("12345678", allText, StringComparison.Ordinal);
        Assert.DoesNotContain("Alice", allText, StringComparison.Ordinal);
        Assert.DoesNotContain("FILE-CONTENT", allText, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private static string ReadEntry(ZipArchiveEntry entry)
    {
        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
    }
}
