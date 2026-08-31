using PcBridge.Client.Services;

namespace PcBridge.Client.Tests;

public sealed class CrashDiagnosticWriterTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        $"pcbridge-crash-log-{Guid.NewGuid():N}");

    [Fact]
    public void Diagnostic_omits_exception_messages_paths_codes_and_private_keys()
    {
        var exception = new InvalidOperationException(
            "12345678 C:\\Users\\Alice\\private.txt FILE-CONTENT " +
            "-----BEGIN PRIVATE KEY----- secret -----END PRIVATE KEY-----",
            new IOException("\\\\server\\share\\secret.zip 87654321"));

        var diagnostic = CrashDiagnosticWriter.Format(exception, DateTimeOffset.Parse("2026-08-31T10:00:00Z"));

        Assert.Contains(typeof(InvalidOperationException).FullName!, diagnostic, StringComparison.Ordinal);
        Assert.Contains(typeof(IOException).FullName!, diagnostic, StringComparison.Ordinal);
        Assert.DoesNotContain("12345678", diagnostic, StringComparison.Ordinal);
        Assert.DoesNotContain("87654321", diagnostic, StringComparison.Ordinal);
        Assert.DoesNotContain("Alice", diagnostic, StringComparison.Ordinal);
        Assert.DoesNotContain("FILE-CONTENT", diagnostic, StringComparison.Ordinal);
        Assert.DoesNotContain("PRIVATE KEY", diagnostic, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", diagnostic, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Writer_keeps_only_the_five_newest_bounded_diagnostics()
    {
        Directory.CreateDirectory(_root);
        for (var index = 0; index < 7; index++)
        {
            var exception = new InvalidOperationException(new string('x', 200_000));
            Assert.True(CrashDiagnosticWriter.TryWrite(
                _root,
                exception,
                new DateTimeOffset(2026, 8, 31, 10, 0, index, TimeSpan.Zero)));
        }

        var logs = Directory.GetFiles(_root, "crash-*.log");
        Assert.Equal(5, logs.Length);
        Assert.All(logs, path => Assert.InRange(new FileInfo(path).Length, 1, CrashDiagnosticWriter.MaximumLogBytes));
        Assert.DoesNotContain(logs, path => Path.GetFileName(path).Contains("100000", StringComparison.Ordinal));
        Assert.DoesNotContain(logs, path => Path.GetFileName(path).Contains("100001", StringComparison.Ordinal));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }
}
