namespace PcBridge.Core.Transfer;

public static class TransferFilePolicy
{
    private const long Fat32MaximumFileSize = 4L * 1024 * 1024 * 1024 - 1;

    public static string GetAvailablePath(string directory, string requestedFileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        var safeName = Path.GetFileName(requestedFileName);
        if (string.IsNullOrWhiteSpace(safeName))
        {
            throw new ArgumentException("파일명이 올바르지 않습니다.", nameof(requestedFileName));
        }

        var candidate = Path.Combine(directory, safeName);
        if (!File.Exists(candidate) && !Directory.Exists(candidate))
        {
            return candidate;
        }

        var extension = Path.GetExtension(safeName);
        var stem = Path.GetFileNameWithoutExtension(safeName);
        for (var index = 1; index < int.MaxValue; index++)
        {
            candidate = Path.Combine(directory, $"{stem} ({index}){extension}");
            if (!File.Exists(candidate) && !Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new IOException("사용 가능한 파일명을 만들 수 없습니다.");
    }

    public static string? ValidateFileSystem(string driveFormat, long fileSize)
    {
        if (string.Equals(driveFormat, "FAT32", StringComparison.OrdinalIgnoreCase) && fileSize > Fat32MaximumFileSize)
        {
            return "FAT32 USB에는 4GB가 넘는 파일을 저장할 수 없습니다. exFAT 또는 NTFS를 사용하세요.";
        }

        return null;
    }
}
