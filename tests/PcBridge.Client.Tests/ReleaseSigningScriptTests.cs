using System.Diagnostics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace PcBridge.Client.Tests;

public sealed class ReleaseSigningScriptTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        $"pcbridge-signing-{Guid.NewGuid():N}");

    [Fact]
    public async Task Signing_script_adds_a_sha256_authenticode_signature_from_a_password_protected_pfx()
    {
        Directory.CreateDirectory(_root);
        const string password = "test-only-pfx-password";
        var pfxPath = Path.Combine(_root, "test-signing.pfx");
        using var certificate = CreateCodeSigningCertificate();
        await File.WriteAllBytesAsync(pfxPath, certificate.Export(X509ContentType.Pfx, password));
        var target = Path.Combine(_root, "signed-test.dll");
        File.Copy(typeof(ReleaseSigningScriptTests).Assembly.Location, target);
        var script = Path.Combine(FindWorkspaceRoot(), "scripts", "sign-artifact.ps1");

        var result = await RunPowerShellAsync(
            script,
            new Dictionary<string, string> { ["PCBRIDGE_TEST_PFX_PASSWORD"] = password },
            "-Path", target,
            "-CertificatePath", pfxPath,
            "-CertificatePasswordEnvironmentVariable", "PCBRIDGE_TEST_PFX_PASSWORD",
            "-TimestampUrl", "",
            "-AllowUntrustedCertificate");

        Assert.True(result.ExitCode == 0, result.Output);
        using var signer = new X509Certificate2(X509Certificate.CreateFromSignedFile(target));
        Assert.Equal(certificate.Thumbprint, signer.Thumbprint);
        Assert.Contains("signed-test.dll", result.Output, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Signing_script_fails_closed_when_the_pfx_password_is_wrong()
    {
        Directory.CreateDirectory(_root);
        var pfxPath = Path.Combine(_root, "test-signing.pfx");
        using var certificate = CreateCodeSigningCertificate();
        await File.WriteAllBytesAsync(pfxPath, certificate.Export(X509ContentType.Pfx, "correct"));
        var target = Path.Combine(_root, "unsigned-test.dll");
        File.Copy(typeof(ReleaseSigningScriptTests).Assembly.Location, target);
        var before = SHA256.HashData(await File.ReadAllBytesAsync(target));
        var script = Path.Combine(FindWorkspaceRoot(), "scripts", "sign-artifact.ps1");

        var result = await RunPowerShellAsync(
            script,
            new Dictionary<string, string> { ["PCBRIDGE_TEST_PFX_PASSWORD"] = "wrong" },
            "-Path", target,
            "-CertificatePath", pfxPath,
            "-CertificatePasswordEnvironmentVariable", "PCBRIDGE_TEST_PFX_PASSWORD");

        Assert.NotEqual(0, result.ExitCode);
        Assert.Equal(before, SHA256.HashData(await File.ReadAllBytesAsync(target)));
    }

    private static X509Certificate2 CreateCodeSigningCertificate()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(
            "CN=PC Bridge Test Signing",
            rsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(
            X509KeyUsageFlags.DigitalSignature,
            critical: true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
            new OidCollection { new Oid("1.3.6.1.5.5.7.3.3") },
            critical: true));
        return request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddMinutes(-5),
            DateTimeOffset.UtcNow.AddDays(1));
    }

    private static async Task<(int ExitCode, string Output)> RunPowerShellAsync(
        string script,
        IReadOnlyDictionary<string, string> environment,
        params string[] arguments)
    {
        var startInfo = new ProcessStartInfo("powershell.exe")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-ExecutionPolicy");
        startInfo.ArgumentList.Add("Bypass");
        startInfo.ArgumentList.Add("-File");
        startInfo.ArgumentList.Add(script);
        foreach (var argument in arguments) startInfo.ArgumentList.Add(argument);
        foreach (var (key, value) in environment) startInfo.Environment[key] = value;

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("PowerShell 테스트 프로세스를 시작하지 못했습니다.");
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
        var output = await outputTask + await errorTask;
        return (process.ExitCode, output);
    }

    private static string FindWorkspaceRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "PcBridge.slnx"))) return directory.FullName;
            directory = directory.Parent;
        }
        throw new DirectoryNotFoundException("PC Bridge 작업 폴더를 찾을 수 없습니다.");
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }
}
