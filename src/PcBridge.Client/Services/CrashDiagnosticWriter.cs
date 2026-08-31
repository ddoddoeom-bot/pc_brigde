using System.Globalization;
using System.IO;
using System.Text;

namespace PcBridge.Client.Services;

public static class CrashDiagnosticWriter
{
    public const int MaximumLogBytes = 64 * 1024;
    private const int MaximumExceptionDepth = 8;
    private const int MaximumStackFramesPerException = 100;
    private const int MaximumStackFrameCharacters = 512;
    private const int MaximumLogFiles = 5;
    private static readonly byte[] TruncationMarker = Encoding.UTF8.GetBytes("\n[diagnostic truncated]\n");

    public static bool TryWrite(
        string logDirectory,
        Exception exception,
        DateTimeOffset? occurredAt = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(logDirectory);
        ArgumentNullException.ThrowIfNull(exception);

        try
        {
            var resolvedDirectory = Path.GetFullPath(logDirectory);
            Directory.CreateDirectory(resolvedDirectory);
            var timestamp = occurredAt ?? DateTimeOffset.UtcNow;
            var fileName = $"crash-{timestamp.UtcDateTime:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.log";
            var finalPath = Path.Combine(resolvedDirectory, fileName);
            var temporaryPath = finalPath + ".new";
            try
            {
                File.WriteAllBytes(temporaryPath, EncodeBounded(Format(exception, timestamp)));
                File.Move(temporaryPath, finalPath);
            }
            finally
            {
                if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
            }

            Rotate(resolvedDirectory);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static string Format(Exception exception, DateTimeOffset? occurredAt = null)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var builder = new StringBuilder();
        builder.AppendLine("PC Bridge crash diagnostic");
        builder.AppendLine("Schema: 1");
        builder.Append("OccurredUtc: ")
            .AppendLine((occurredAt ?? DateTimeOffset.UtcNow).UtcDateTime.ToString("O", CultureInfo.InvariantCulture));

        var current = exception;
        for (var depth = 0; current is not null && depth < MaximumExceptionDepth; depth++)
        {
            builder.Append("Exception[").Append(depth).AppendLine("]:");
            builder.Append("  Type: ").AppendLine(current.GetType().FullName ?? current.GetType().Name);
            builder.Append("  HResult: 0x").AppendLine(current.HResult.ToString("X8", CultureInfo.InvariantCulture));
            AppendSafeStack(builder, current.StackTrace);
            current = current.InnerException;
        }

        if (current is not null) builder.AppendLine("Inner exceptions truncated.");
        return builder.ToString();
    }

    private static void AppendSafeStack(StringBuilder builder, string? stackTrace)
    {
        if (string.IsNullOrWhiteSpace(stackTrace))
        {
            builder.AppendLine("  Stack: unavailable");
            return;
        }

        builder.AppendLine("  Stack:");
        foreach (var rawFrame in stackTrace.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                     .Take(MaximumStackFramesPerException))
        {
            var frame = rawFrame.Trim();
            var sourceIndex = frame.IndexOf(" in ", StringComparison.Ordinal);
            if (sourceIndex >= 0) frame = frame[..sourceIndex];
            if (frame.Length > MaximumStackFrameCharacters)
                frame = frame[..MaximumStackFrameCharacters];
            builder.Append("    ").AppendLine(frame);
        }
    }

    private static byte[] EncodeBounded(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        if (bytes.Length <= MaximumLogBytes) return bytes;

        var contentLength = MaximumLogBytes - TruncationMarker.Length;
        while (contentLength > 0 && (bytes[contentLength] & 0b1100_0000) == 0b1000_0000)
            contentLength--;
        var bounded = new byte[contentLength + TruncationMarker.Length];
        Array.Copy(bytes, bounded, contentLength);
        Array.Copy(TruncationMarker, 0, bounded, contentLength, TruncationMarker.Length);
        return bounded;
    }

    private static void Rotate(string logDirectory)
    {
        foreach (var obsolete in Directory
                     .EnumerateFiles(logDirectory, "crash-*.log", SearchOption.TopDirectoryOnly)
                     .OrderByDescending(Path.GetFileName, StringComparer.Ordinal)
                     .Skip(MaximumLogFiles))
        {
            try { File.Delete(obsolete); }
            catch { /* Rotation failure must not mask the original crash. */ }
        }
    }
}
