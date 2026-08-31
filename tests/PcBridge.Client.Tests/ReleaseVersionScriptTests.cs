using System.Diagnostics;
using System.Xml.Linq;

namespace PcBridge.Client.Tests;

public sealed class ReleaseVersionScriptTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        $"pcbridge-release-version-{Guid.NewGuid():N}");

    [Fact]
    public async Task Set_script_moves_0_9_directly_to_the_explicit_1_0_release()
    {
        Directory.CreateDirectory(_root);
        var versionProps = Path.Combine(_root, "Directory.Build.props");
        await File.WriteAllTextAsync(versionProps, Props("0.9.0"));
        var script = Path.Combine(FindWorkspaceRoot(), "scripts", "set-release-version.ps1");

        await RunPowerShellAsync(script, "-VersionProps", versionProps, "-Version", "1.0.0");

        AssertVersion(versionProps, "1.0.0");
    }

    [Fact]
    public async Task Set_script_preserves_a_single_trailing_newline()
    {
        Directory.CreateDirectory(_root);
        var versionProps = Path.Combine(_root, "Directory.Build.props");
        await File.WriteAllTextAsync(versionProps, Props("0.9.0") + Environment.NewLine);
        var script = Path.Combine(FindWorkspaceRoot(), "scripts", "set-release-version.ps1");

        await RunPowerShellAsync(script, "-VersionProps", versionProps, "-Version", "1.0.0");

        var contents = await File.ReadAllTextAsync(versionProps);
        Assert.EndsWith(Environment.NewLine, contents, StringComparison.Ordinal);
        Assert.False(contents.EndsWith(Environment.NewLine + Environment.NewLine, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Set_script_uses_the_repository_props_file_when_the_path_is_omitted()
    {
        var scriptsDirectory = Path.Combine(_root, "scripts");
        Directory.CreateDirectory(scriptsDirectory);
        var versionProps = Path.Combine(_root, "Directory.Build.props");
        await File.WriteAllTextAsync(versionProps, Props("0.9.0") + Environment.NewLine);
        var copiedScript = Path.Combine(scriptsDirectory, "set-release-version.ps1");
        File.Copy(
            Path.Combine(FindWorkspaceRoot(), "scripts", "set-release-version.ps1"),
            copiedScript);

        await RunPowerShellAsync(copiedScript, "-Version", "1.0.0");

        AssertVersion(versionProps, "1.0.0");
    }

    [Fact]
    public async Task Set_script_rejects_non_three_part_or_prerelease_versions_without_mutating_props()
    {
        Directory.CreateDirectory(_root);
        var versionProps = Path.Combine(_root, "Directory.Build.props");
        await File.WriteAllTextAsync(versionProps, Props("0.9.0"));
        var script = Path.Combine(FindWorkspaceRoot(), "scripts", "set-release-version.ps1");

        foreach (var invalid in new[] { "1.0", "1.0.0-beta", "v1.0.0", "1.0.0.0" })
        {
            var result = await RunPowerShellResultAsync(
                script,
                "-VersionProps", versionProps,
                "-Version", invalid);

            Assert.NotEqual(0, result.ExitCode);
            AssertVersion(versionProps, "0.9.0");
        }
    }

    [Fact]
    public async Task Combined_release_uses_one_explicit_version_for_all_three_distributions()
    {
        Directory.CreateDirectory(_root);
        var versionProps = Path.Combine(_root, "Directory.Build.props");
        await File.WriteAllTextAsync(versionProps, Props("0.9.0"));
        var portableProbe = Path.Combine(_root, "portable-probe.ps1");
        var installerProbe = Path.Combine(_root, "installer-probe.ps1");
        var storeProbe = Path.Combine(_root, "store-probe.ps1");
        await File.WriteAllTextAsync(portableProbe, ProbeScript(versionProps, "portable-version.txt"));
        await File.WriteAllTextAsync(installerProbe, ProbeScript(versionProps, "installer-version.txt"));
        await File.WriteAllTextAsync(storeProbe, ProbeScript(versionProps, "store-version.txt"));
        var script = Path.Combine(FindWorkspaceRoot(), "scripts", "publish-release.ps1");

        await RunPowerShellAsync(
            script,
            "-Version", "1.0.0",
            "-VersionProps", versionProps,
            "-PortableScript", portableProbe,
            "-InstallerScript", installerProbe,
            "-StoreScript", storeProbe,
            "-OutputRoot", _root);

        AssertVersion(versionProps, "1.0.0");
        Assert.Equal("1.0.0", (await File.ReadAllTextAsync(Path.Combine(_root, "portable-version.txt"))).Trim());
        Assert.Equal("1.0.0", (await File.ReadAllTextAsync(Path.Combine(_root, "installer-version.txt"))).Trim());
        Assert.Equal("1.0.0", (await File.ReadAllTextAsync(Path.Combine(_root, "store-version.txt"))).Trim());
    }

    [Fact]
    public async Task Combined_release_without_a_version_reuses_current_version_without_incrementing()
    {
        Directory.CreateDirectory(_root);
        var versionProps = Path.Combine(_root, "Directory.Build.props");
        await File.WriteAllTextAsync(versionProps, Props("1.2.3"));
        var portableProbe = Path.Combine(_root, "portable-probe.ps1");
        var installerProbe = Path.Combine(_root, "installer-probe.ps1");
        var storeProbe = Path.Combine(_root, "store-probe.ps1");
        await File.WriteAllTextAsync(portableProbe, ProbeScript(versionProps, "portable-version.txt"));
        await File.WriteAllTextAsync(installerProbe, ProbeScript(versionProps, "installer-version.txt"));
        await File.WriteAllTextAsync(storeProbe, ProbeScript(versionProps, "store-version.txt"));
        var script = Path.Combine(FindWorkspaceRoot(), "scripts", "publish-release.ps1");

        await RunPowerShellAsync(
            script,
            "-VersionProps", versionProps,
            "-PortableScript", portableProbe,
            "-InstallerScript", installerProbe,
            "-StoreScript", storeProbe,
            "-OutputRoot", _root);

        AssertVersion(versionProps, "1.2.3");
    }

    [Fact]
    public async Task Combined_release_forwards_partner_center_identity_only_to_the_store_build()
    {
        Directory.CreateDirectory(_root);
        var versionProps = Path.Combine(_root, "Directory.Build.props");
        await File.WriteAllTextAsync(versionProps, Props("1.0.0"));
        var portableProbe = Path.Combine(_root, "portable-probe.ps1");
        var installerProbe = Path.Combine(_root, "installer-probe.ps1");
        var storeProbe = Path.Combine(_root, "store-identity-probe.ps1");
        await File.WriteAllTextAsync(portableProbe, ProbeScript(versionProps, "portable-version.txt"));
        await File.WriteAllTextAsync(installerProbe, ProbeScript(versionProps, "installer-version.txt"));
        await File.WriteAllTextAsync(storeProbe,
            "param([string]$OutputRoot,[string]$PackageName,[string]$Publisher,[string]$PublisherDisplayName,[int]$StoreRevision,[switch]$StoreSubmission) " +
            "Set-Content -LiteralPath (Join-Path $OutputRoot 'store-identity.txt') -Value \"$PackageName|$Publisher|$PublisherDisplayName|$StoreRevision|$StoreSubmission\" -NoNewline");
        var script = Path.Combine(FindWorkspaceRoot(), "scripts", "publish-release.ps1");

        await RunPowerShellAsync(
            script,
            "-VersionProps", versionProps,
            "-PortableScript", portableProbe,
            "-InstallerScript", installerProbe,
            "-StoreScript", storeProbe,
            "-OutputRoot", _root,
            "-PackageName", "12345Ddoddoeom.PCBridge",
            "-Publisher", "CN=01234567-89ab-cdef-0123-456789abcdef",
            "-PublisherDisplayName", "Ddoddoeom",
            "-StoreRevision", "9",
            "-StoreSubmission");

        Assert.Equal(
            "12345Ddoddoeom.PCBridge|CN=01234567-89ab-cdef-0123-456789abcdef|Ddoddoeom|9|True",
            await File.ReadAllTextAsync(Path.Combine(_root, "store-identity.txt")));
    }

    [Fact]
    public async Task Combined_release_passes_signing_inputs_to_both_distribution_builds()
    {
        Directory.CreateDirectory(_root);
        var versionProps = Path.Combine(_root, "Directory.Build.props");
        await File.WriteAllTextAsync(versionProps, Props("0.4.0"));
        var portableProbe = Path.Combine(_root, "portable-signing-probe.ps1");
        var installerProbe = Path.Combine(_root, "installer-signing-probe.ps1");
        var storeProbe = Path.Combine(_root, "store-signing-probe.ps1");
        await File.WriteAllTextAsync(portableProbe, SigningProbeScript("portable-signing.txt"));
        await File.WriteAllTextAsync(installerProbe, SigningProbeScript("installer-signing.txt"));
        await File.WriteAllTextAsync(storeProbe, SigningProbeScript("store-signing.txt"));
        var script = Path.Combine(FindWorkspaceRoot(), "scripts", "publish-release.ps1");
        var certificate = Path.Combine(_root, "release certificate.pfx");

        await RunPowerShellAsync(
            script,
            "-VersionProps", versionProps,
            "-PortableScript", portableProbe,
            "-InstallerScript", installerProbe,
            "-StoreScript", storeProbe,
            "-OutputRoot", _root,
            "-CertificatePath", certificate,
            "-CertificatePasswordEnvironmentVariable", "PCBRIDGE_RELEASE_PASSWORD",
            "-TimestampUrl", "https://timestamp.example.test");

        const string expected = "release certificate.pfx|PCBRIDGE_RELEASE_PASSWORD|https://timestamp.example.test";
        Assert.Equal(expected, await File.ReadAllTextAsync(Path.Combine(_root, "portable-signing.txt")));
        Assert.Equal(expected, await File.ReadAllTextAsync(Path.Combine(_root, "installer-signing.txt")));
        Assert.Equal(expected, await File.ReadAllTextAsync(Path.Combine(_root, "store-signing.txt")));
    }

    [Fact]
    public async Task Required_trusted_signing_fails_before_version_increment_or_publish_without_a_certificate()
    {
        Directory.CreateDirectory(_root);
        var versionProps = Path.Combine(_root, "Directory.Build.props");
        await File.WriteAllTextAsync(versionProps, Props("0.7.0"));
        var portableProbe = Path.Combine(_root, "portable-probe.ps1");
        var installerProbe = Path.Combine(_root, "installer-probe.ps1");
        var storeProbe = Path.Combine(_root, "store-probe.ps1");
        await File.WriteAllTextAsync(portableProbe, ProbeScript(versionProps, "portable-version.txt"));
        await File.WriteAllTextAsync(installerProbe, ProbeScript(versionProps, "installer-version.txt"));
        await File.WriteAllTextAsync(storeProbe, ProbeScript(versionProps, "store-version.txt"));
        var script = Path.Combine(FindWorkspaceRoot(), "scripts", "publish-release.ps1");

        var result = await RunPowerShellResultAsync(
            script,
            "-VersionProps", versionProps,
            "-PortableScript", portableProbe,
            "-InstallerScript", installerProbe,
            "-StoreScript", storeProbe,
            "-OutputRoot", _root,
            "-RequireTrustedSignature");

        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("-CertificatePath", result.Output, StringComparison.Ordinal);
        AssertVersion(versionProps, "0.7.0");
        Assert.False(File.Exists(Path.Combine(_root, "portable-version.txt")));
        Assert.False(File.Exists(Path.Combine(_root, "installer-version.txt")));
    }

    [Fact]
    public async Task Unsigned_combined_build_is_labeled_as_a_local_candidate_not_an_official_release()
    {
        Directory.CreateDirectory(_root);
        var versionProps = Path.Combine(_root, "Directory.Build.props");
        await File.WriteAllTextAsync(versionProps, Props("1.0.0"));
        var probe = Path.Combine(_root, "distribution-probe.ps1");
        var sbomProbe = Path.Combine(_root, "sbom-probe.ps1");
        await File.WriteAllTextAsync(probe, "param([string]$OutputRoot)");
        await File.WriteAllTextAsync(sbomProbe, "param([string]$WorkspaceRoot,[string]$VersionProps,[string]$OutputPath)");
        var script = Path.Combine(FindWorkspaceRoot(), "scripts", "publish-release.ps1");

        var result = await RunPowerShellResultAsync(
            script,
            "-VersionProps", versionProps,
            "-PortableScript", probe,
            "-InstallerScript", probe,
            "-StoreScript", probe,
            "-SbomScript", sbomProbe,
            "-OutputRoot", _root);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("LOCAL RELEASE CANDIDATE", result.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("OFFICIAL RELEASE", result.Output, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private static string Props(string product) =>
        $"<Project><PropertyGroup><PcBridgeVersion>{product}</PcBridgeVersion></PropertyGroup></Project>";

    private static string ProbeScript(string versionProps, string outputName)
    {
        var escapedProps = versionProps.Replace("'", "''", StringComparison.Ordinal);
        return $"param([string]$OutputRoot) [xml]$doc = Get-Content -LiteralPath '{escapedProps}' -Raw; Set-Content -LiteralPath (Join-Path $OutputRoot '{outputName}') -Value $doc.Project.PropertyGroup.PcBridgeVersion -NoNewline";
    }

    private static string SigningProbeScript(string outputName) =>
        $"param([string]$OutputRoot,[string]$CertificatePath,[string]$CertificatePasswordEnvironmentVariable,[string]$TimestampUrl,[string]$SignToolPath) " +
        $"$value = [System.IO.Path]::GetFileName($CertificatePath) + '|' + $CertificatePasswordEnvironmentVariable + '|' + $TimestampUrl; " +
        $"Set-Content -LiteralPath (Join-Path $OutputRoot '{outputName}') -Value $value -NoNewline";

    private static void AssertVersion(string path, string product)
    {
        var document = XDocument.Load(path);
        Assert.Equal(product, document.Descendants("PcBridgeVersion").Single().Value);
    }

    private static async Task RunPowerShellAsync(string script, params string[] arguments)
    {
        var result = await RunPowerShellResultAsync(script, arguments);
        Assert.True(result.ExitCode == 0, $"PowerShell exit {result.ExitCode}\n{result.Output}");
    }

    private static async Task<(int ExitCode, string Output)> RunPowerShellResultAsync(
        string script,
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

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("PowerShell 테스트 프로세스를 시작하지 못했습니다.");
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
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
}
