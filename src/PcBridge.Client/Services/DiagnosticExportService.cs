using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;

namespace PcBridge.Client.Services;

public static class DiagnosticExportService
{
    private const string Header = "PC Bridge crash diagnostic";
    private const string Schema = "Schema: 1";
    private const int MaximumExportedLogs = 5;

    public static async Task<int> ExportAsync(
        string logDirectory,
        string destinationZip,
        string productVersion,
        string cultureName,
        DateTimeOffset? exportedAt = null,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(logDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationZip);
        ArgumentException.ThrowIfNullOrWhiteSpace(productVersion);
        ArgumentException.ThrowIfNullOrWhiteSpace(cultureName);

        var resolvedLogs = Path.GetFullPath(logDirectory);
        var resolvedDestination = Path.GetFullPath(destinationZip);
        Directory.CreateDirectory(Path.GetDirectoryName(resolvedDestination)!);
        var safeLogs = Directory.Exists(resolvedLogs)
            ? Directory.EnumerateFiles(resolvedLogs, "crash-*.log", SearchOption.TopDirectoryOnly)
                .Select(path => new FileInfo(path))
                .Where(file => file.Length is > 0 and <= CrashDiagnosticWriter.MaximumLogBytes)
                .Where(IsSchemaOneDiagnostic)
                .OrderByDescending(file => file.Name, StringComparer.Ordinal)
                .Take(MaximumExportedLogs)
                .ToArray()
            : [];

        var temporaryPath = resolvedDestination + $".new-{Guid.NewGuid():N}";
        try
        {
            await using (var output = new FileStream(
                temporaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                64 * 1024,
                FileOptions.Asynchronous | FileOptions.WriteThrough))
            using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: false))
            {
                var infoEntry = archive.CreateEntry("diagnostic-info.txt", CompressionLevel.Optimal);
                await using (var infoStream = infoEntry.Open())
                await using (var writer = new StreamWriter(infoStream, new UTF8Encoding(false), leaveOpen: false))
                {
                    await writer.WriteAsync(BuildProductInfo(
                        productVersion,
                        cultureName,
                        safeLogs.Length,
                        exportedAt ?? DateTimeOffset.UtcNow));
                }

                foreach (var file in safeLogs)
                {
                    ct.ThrowIfCancellationRequested();
                    var entry = archive.CreateEntry(file.Name, CompressionLevel.Optimal);
                    await using var source = new FileStream(
                        file.FullName,
                        FileMode.Open,
                        FileAccess.Read,
                        FileShare.ReadWrite | FileShare.Delete,
                        64 * 1024,
                        FileOptions.Asynchronous | FileOptions.SequentialScan);
                    await using var destination = entry.Open();
                    await source.CopyToAsync(destination, 64 * 1024, ct);
                }
            }

            File.Move(temporaryPath, resolvedDestination, overwrite: true);
            return safeLogs.Length;
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }

    private static bool IsSchemaOneDiagnostic(FileInfo file)
    {
        try
        {
            using var reader = new StreamReader(file.FullName, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            return string.Equals(reader.ReadLine(), Header, StringComparison.Ordinal) &&
                   string.Equals(reader.ReadLine(), Schema, StringComparison.Ordinal);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string BuildProductInfo(
        string productVersion,
        string cultureName,
        int logCount,
        DateTimeOffset exportedAt) =>
        string.Join('\n',
        [
            "PC Bridge diagnostic export",
            "Schema: 1",
            $"Version: {productVersion}",
            $"Culture: {cultureName}",
            $"OS: {RuntimeInformation.OSDescription}",
            $"Architecture: {RuntimeInformation.ProcessArchitecture}",
            $"ExportedUtc: {exportedAt.UtcDateTime.ToString("O", CultureInfo.InvariantCulture)}",
            $"DiagnosticLogCount: {logCount}",
            string.Empty
        ]);
}
