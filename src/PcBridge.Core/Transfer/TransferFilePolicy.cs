namespace PcBridge.Core.Transfer;

public static class TransferFilePolicy
{
    private const long Fat32MaximumFileSize = 4L * 1024 * 1024 * 1024 - 1;
    private const int MaximumReceivedFileNameCharacters = 240;
    private static readonly HashSet<string> ReservedWindowsNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CLOCK$",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    public static string ValidateReceivedFileName(string requestedFileName)
    {
        if (string.IsNullOrWhiteSpace(requestedFileName) ||
            requestedFileName.Length > MaximumReceivedFileNameCharacters ||
            !string.Equals(requestedFileName, Path.GetFileName(requestedFileName), StringComparison.Ordinal) ||
            requestedFileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            requestedFileName.EndsWith(' ') ||
            requestedFileName.EndsWith('.'))
        {
            throw new InvalidDataException("받을 파일명이 올바르지 않습니다.");
        }

        var stem = Path.GetFileNameWithoutExtension(requestedFileName);
        if (ReservedWindowsNames.Contains(stem))
        {
            throw new InvalidDataException("Windows에서 사용할 수 없는 파일명입니다.");
        }
        return requestedFileName;
    }

    public static string GetAvailablePath(string directory, string requestedFileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        var safeName = ValidateReceivedFileName(requestedFileName);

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
