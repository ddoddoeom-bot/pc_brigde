using PcBridge.Core.Contracts;
using PcBridge.Core.P2p;
using PcBridge.Core.Portable;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Diagnostics;

namespace PcBridge.Client.Services;

public sealed class PreparedPayload(
    string path,
    TransferManifestDto manifest,
    bool isTemporary)
{
    private int _activeUses;

    public string Path { get; } = path;
    public TransferManifestDto Manifest { get; } = manifest;
    public bool IsTemporary { get; } = isTemporary;

    public IDisposable AcquireUse()
    {
        if (!IsTemporary) return EmptyPayloadUse.Instance;
        Interlocked.Increment(ref _activeUses);
        return new PayloadUse(this);
    }

    private void ReleaseUse()
    {
        if (Interlocked.Decrement(ref _activeUses) != 0) return;
        TryDeleteTemporaryFile(Path);
    }

    private static void TryDeleteTemporaryFile(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // Cleanup is best effort; transfer status must remain authoritative.
        }
    }

    private sealed class PayloadUse(PreparedPayload owner) : IDisposable
    {
        private PreparedPayload? _owner = owner;

        public void Dispose() => Interlocked.Exchange(ref _owner, null)?.ReleaseUse();
    }

    private sealed class EmptyPayloadUse : IDisposable
    {
        public static EmptyPayloadUse Instance { get; } = new();
        public void Dispose() { }
    }
}

public enum PayloadPreparationStage
{
    Scanning,
    Compressing,
    Verifying,
    Completed
}

public sealed record PayloadPreparationProgress(
    PayloadPreparationStage Stage,
    string CurrentItem,
    long ProcessedBytes,
    long TotalBytes,
    int CompletedFileCount,
    int TotalFileCount)
{
    public int Percent
    {
        get
        {
            if (Stage == PayloadPreparationStage.Completed) return 100;
            if (TotalBytes > 0)
            {
                return (int)Math.Clamp(Math.Round(ProcessedBytes * 100d / TotalBytes), 0, 100);
            }
            if (TotalFileCount > 0)
            {
                return (int)Math.Clamp(Math.Round(CompletedFileCount * 100d / TotalFileCount), 0, 100);
            }
            return 0;
        }
    }
}

public sealed class PayloadPreparer(PortablePaths paths)
{
    private const int CopyBufferSize = 1024 * 1024;

    public Task<PreparedPayload> PrepareAsync(
        IReadOnlyList<string> selectedPaths,
        CancellationToken ct = default) =>
        PrepareAsync(selectedPaths, progress: null, ct);

    public async Task<PreparedPayload> PrepareAsync(
        IReadOnlyList<string> selectedPaths,
        IProgress<PayloadPreparationProgress>? progress,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(selectedPaths);
        if (selectedPaths.Count == 0)
        {
            throw new ArgumentException("보낼 파일이나 폴더를 선택하세요.", nameof(selectedPaths));
        }

        string payloadPath;
        string payloadName;
        bool temporary;
        List<TransferFileDto> files;
        long sourceBytes;
        progress?.Report(new PayloadPreparationProgress(
            PayloadPreparationStage.Scanning,
            Path.GetFileName(selectedPaths[0]),
            0,
            0,
            0,
            0));

        if (selectedPaths.Count == 1 && File.Exists(selectedPaths[0]))
        {
            payloadPath = Path.GetFullPath(selectedPaths[0]);
            if ((File.GetAttributes(payloadPath) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("바로가기 또는 심볼릭 링크 파일은 보낼 수 없습니다.");
            payloadName = Path.GetFileName(payloadPath);
            temporary = false;
            sourceBytes = new FileInfo(payloadPath).Length;
            files = [new TransferFileDto(Path.GetFileName(payloadPath), sourceBytes)];
        }
        else
        {
            payloadPath = Path.Combine(paths.TempDirectory, $"보낼파일-{Guid.NewGuid():N}.zip");
            payloadName = GetArchivePayloadName(selectedPaths[0]);
            temporary = true;
            files = [];
            try
            {
                var sourceFiles = await Task.Run(() => ResolveSourceFiles(selectedPaths), ct);
                if (sourceFiles.Count == 0)
                {
                    throw new InvalidDataException("선택한 폴더에 보낼 파일이 없습니다.");
                }
                sourceBytes = sourceFiles.Sum(file => file.Length);
                await Task.Run(
                    () => CreateArchiveAsync(payloadPath, sourceFiles, sourceBytes, files, progress, ct),
                    ct);
            }
            catch
            {
                TryDeleteTemporaryFile(payloadPath);
                throw;
            }
        }

        try
        {
            progress?.Report(new PayloadPreparationProgress(
                PayloadPreparationStage.Verifying,
                payloadName,
                sourceBytes,
                sourceBytes,
                files.Count,
                files.Count));
            await using var stream = new FileStream(
                payloadPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                CopyBufferSize,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            var hash = Convert.ToHexString(await SHA256.HashDataAsync(stream, ct));
            var info = new FileInfo(payloadPath);
            progress?.Report(new PayloadPreparationProgress(
                PayloadPreparationStage.Completed,
                payloadName,
                sourceBytes,
                sourceBytes,
                files.Count,
                files.Count));
            var manifest = new TransferManifestDto(payloadName, info.Length, hash, files);
            P2pProtocolLimits.ValidateManifest(manifest);
            return new PreparedPayload(
                payloadPath,
                manifest,
                temporary);
        }
        catch
        {
            if (temporary) TryDeleteTemporaryFile(payloadPath);
            throw;
        }
    }

    private static string GetArchivePayloadName(string firstSelectedPath)
    {
        var firstName = Path.GetFileName(firstSelectedPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        var baseName = Directory.Exists(firstSelectedPath)
            ? firstName
            : Path.GetFileNameWithoutExtension(firstName);
        if (string.IsNullOrWhiteSpace(baseName)) baseName = firstName;
        return $"{baseName}.zip";
    }

    public static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return $"{value:0.##} {units[unit]}";
    }

    private static List<PayloadSourceFile> ResolveSourceFiles(IReadOnlyList<string> selectedPaths)
    {
        var sourceFiles = new List<PayloadSourceFile>();
        var enumerationOptions = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = false,
            ReturnSpecialDirectories = false,
            AttributesToSkip = FileAttributes.ReparsePoint
        };

        void Add(PayloadSourceFile sourceFile)
        {
            if (sourceFiles.Count >= P2pProtocolLimits.MaximumManifestFiles)
            {
                throw new InvalidDataException(
                    $"한 번에 보낼 수 있는 파일은 {P2pProtocolLimits.MaximumManifestFiles:N0}개까지입니다.");
            }
            sourceFiles.Add(sourceFile);
        }

        foreach (var selected in selectedPaths)
        {
            if (File.Exists(selected))
            {
                var info = new FileInfo(selected);
                if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("바로가기 또는 심볼릭 링크 파일은 보낼 수 없습니다.");
                Add(new PayloadSourceFile(info.FullName, info.Name, info.Length));
            }
            else if (Directory.Exists(selected))
            {
                var root = new DirectoryInfo(selected);
                if ((root.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("바로가기 또는 심볼릭 링크 폴더는 보낼 수 없습니다.");
                foreach (var file in root.EnumerateFiles("*", enumerationOptions))
                {
                    var relative = Path.Combine(root.Name, Path.GetRelativePath(root.FullName, file.FullName))
                        .Replace('\\', '/');
                    Add(new PayloadSourceFile(file.FullName, relative, file.Length));
                }
            }
            else
            {
                throw new FileNotFoundException("보낼 파일 또는 폴더를 찾을 수 없습니다.", selected);
            }
        }
        return sourceFiles;
    }

    private static async Task CreateArchiveAsync(
        string archivePath,
        IReadOnlyList<PayloadSourceFile> sourceFiles,
        long totalBytes,
        List<TransferFileDto> files,
        IProgress<PayloadPreparationProgress>? progress,
        CancellationToken ct)
    {
        long processedBytes = 0;
        var buffer = new byte[CopyBufferSize];
        var progressClock = Stopwatch.StartNew();
        var lastProgressAt = TimeSpan.Zero;
        var progressWasReported = false;
        using var archive = ZipFile.Open(archivePath, ZipArchiveMode.Create);

        void ReportProgress(PayloadSourceFile sourceFile, int completedFileCount, bool force = false)
        {
            var now = progressClock.Elapsed;
            if (!force && progressWasReported && now - lastProgressAt < TimeSpan.FromMilliseconds(100)) return;
            progress?.Report(new PayloadPreparationProgress(
                PayloadPreparationStage.Compressing,
                sourceFile.EntryName,
                processedBytes,
                totalBytes,
                completedFileCount,
                sourceFiles.Count));
            progressWasReported = true;
            lastProgressAt = now;
        }

        for (var index = 0; index < sourceFiles.Count; index++)
        {
            ct.ThrowIfCancellationRequested();
            var sourceFile = sourceFiles[index];
            var entry = archive.CreateEntry(sourceFile.EntryName, CompressionLevel.Fastest);
            await using var source = new FileStream(
                sourceFile.Path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                CopyBufferSize,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            await using var destination = entry.Open();
            int bytesRead;
            while ((bytesRead = await source.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                await destination.WriteAsync(buffer.AsMemory(0, bytesRead), ct).ConfigureAwait(false);
                processedBytes += bytesRead;
                ReportProgress(sourceFile, index);
            }

            files.Add(new TransferFileDto(sourceFile.EntryName, sourceFile.Length));
            ReportProgress(sourceFile, index + 1);
        }

        if (sourceFiles.Count > 0)
        {
            ReportProgress(sourceFiles[^1], sourceFiles.Count, force: true);
        }
    }

    private static void TryDeleteTemporaryFile(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // The original failure is more useful than a best-effort cleanup failure.
        }
    }

    private sealed record PayloadSourceFile(string Path, string EntryName, long Length);
}
