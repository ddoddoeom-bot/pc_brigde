using PcBridge.Core.Contracts;
using PcBridge.Core.P2p;
using PcBridge.Core.Portable;
using PcBridge.Core.Transfer;
using System.IO;
using System.Security.Cryptography;

namespace PcBridge.Client.P2p;

public sealed class PartialTransferStore
{
    private readonly PortablePaths _paths;
    private readonly Func<long, string?> _acceptanceValidator;

    public PartialTransferStore(
        PortablePaths paths,
        Func<long, string?>? acceptanceValidator = null)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _acceptanceValidator = acceptanceValidator ?? ValidateStorage;
    }

    public string GetPartialPath(Guid transferId) =>
        Path.Combine(_paths.TempDirectory, transferId.ToString("N") + ".partial");

    public async Task<long> PrepareAsync(TransferOffer offer, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(offer);
        if (offer.Manifest.TotalBytes < 0)
        {
            throw new InvalidDataException("받을 파일 크기가 올바르지 않습니다.");
        }

        var storageError = _acceptanceValidator(offer.Manifest.TotalBytes);
        if (storageError is not null)
        {
            throw new IOException(storageError);
        }

        var partialPath = GetPartialPath(offer.TransferId);
        Directory.CreateDirectory(_paths.TempDirectory);
        long offset = 0;
        if (File.Exists(partialPath))
        {
            offset = new FileInfo(partialPath).Length;
            if (offset > offer.Manifest.TotalBytes)
            {
                throw new InvalidDataException("임시 파일이 받을 파일보다 큽니다.");
            }

            if (offset != offer.Manifest.TotalBytes && offset % DirectTransferSession.ChunkSize != 0)
            {
                offset -= offset % DirectTransferSession.ChunkSize;
                await using var truncate = new FileStream(
                    partialPath,
                    FileMode.Open,
                    FileAccess.Write,
                    FileShare.None,
                    4096,
                    FileOptions.Asynchronous | FileOptions.WriteThrough);
                truncate.SetLength(offset);
                await truncate.FlushAsync(ct);
            }
        }
        else
        {
            await using var create = new FileStream(
                partialPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                4096,
                FileOptions.Asynchronous | FileOptions.WriteThrough);
            await create.FlushAsync(ct);
        }

        return offset;
    }

    public async Task WriteChunkAsync(
        Guid transferId,
        long offset,
        ReadOnlyMemory<byte> data,
        CancellationToken ct = default)
    {
        if (data.Length is <= 0 or > DirectTransferSession.ChunkSize)
        {
            throw new ArgumentOutOfRangeException(nameof(data));
        }

        var path = GetPartialPath(transferId);
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Write,
            FileShare.None,
            DirectTransferSession.ChunkSize,
            FileOptions.Asynchronous | FileOptions.SequentialScan | FileOptions.WriteThrough);
        if (stream.Length != offset)
        {
            throw new InvalidDataException("임시 파일 위치가 받을 청크 위치와 일치하지 않습니다.");
        }
        stream.Position = offset;
        await stream.WriteAsync(data, ct);
        await stream.FlushAsync(ct);
    }

    public async Task<string> CompleteAsync(
        Guid transferId,
        TransferManifestDto manifest,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        var partialPath = GetPartialPath(transferId);
        var info = new FileInfo(partialPath);
        if (!info.Exists || info.Length != manifest.TotalBytes)
        {
            throw new InvalidDataException("받은 파일 크기가 요청 정보와 일치하지 않습니다.");
        }

        await using (var stream = new FileStream(
            partialPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            128 * 1024,
            FileOptions.Asynchronous | FileOptions.SequentialScan))
        {
            var actualHash = Convert.ToHexString(await SHA256.HashDataAsync(stream, ct));
            if (!string.Equals(actualHash, manifest.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("파일 손상 확인값이 일치하지 않습니다. 임시 파일은 재시도를 위해 보존했습니다.");
            }
        }

        Directory.CreateDirectory(_paths.DownloadDirectory);
        var finalPath = TransferFilePolicy.GetAvailablePath(
            _paths.DownloadDirectory,
            manifest.PayloadName);
        File.Move(partialPath, finalPath);
        return finalPath;
    }

    public void Delete(Guid transferId)
    {
        var path = GetPartialPath(transferId);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private string? ValidateStorage(long size)
    {
        var root = Path.GetPathRoot(_paths.DownloadDirectory);
        if (string.IsNullOrWhiteSpace(root))
        {
            return "저장 드라이브를 찾을 수 없습니다.";
        }

        var drive = new DriveInfo(root);
        if (!drive.IsReady)
        {
            return "USB 또는 저장 드라이브가 준비되지 않았습니다.";
        }
        var fileSystemError = TransferFilePolicy.ValidateFileSystem(drive.DriveFormat, size);
        if (fileSystemError is not null)
        {
            return fileSystemError;
        }
        if (drive.AvailableFreeSpace < size)
        {
            return $"저장 공간이 부족합니다. {size:N0}바이트가 필요합니다.";
        }

        try
        {
            using var probe = File.Create(
                Path.Combine(_paths.TempDirectory, $"write-{Guid.NewGuid():N}.tmp"),
                1,
                FileOptions.DeleteOnClose);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return "USB 또는 저장 위치에 파일을 쓸 수 없습니다.";
        }
        return null;
    }
}
