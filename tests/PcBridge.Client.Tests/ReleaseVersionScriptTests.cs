using System.Diagnostics;
using System.Xml.Linq;

namespace PcBridge.Client.Tests;

public sealed class ReleaseVersionScriptTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        $"pcbridge-release-version-{Guid.NewGuid():N}");

    [Fact]
    public async Task Increment_script_advances_only_the_minor_release_by_one_each_time()
    {
        Directory.CreateDirectory(_root);
        var versionProps = Path.Combine(_root, "Directory.Build.props");
        await File.WriteAllTextAsync(versionProps, Props("0.3.0"));
        var script = Path.Combine(FindWorkspaceRoot(), "scripts", "increment-release-version.ps1");

        await RunPowerShellAsync(script, "-VersionProps", versionProps);
        AssertVersion(versionProps, "0.4.0");

        await RunPowerShellAsync(script, "-VersionProps", versionProps);
        AssertVersion(versionProps, "0.5.0");
    }

    [Fact]
    public async Task Combined_release_increments_once_before_both_distribution_builds()
    {
        Directory.CreateDirectory(_root);
        var versionProps = Path.Combine(_root, "Directory.Build.props");
        await File.WriteAllTextAsync(versionProps, Props("0.3.0"));
        var portableProbe = Path.Combine(_root, "portable-probe.ps1");
        var installerProbe = Path.Combine(_root, "installer-probe.ps1");
        await File.WriteAllTextAsync(portableProbe, ProbeScript(versionProps, "portable-version.txt"));
        await File.WriteAllTextAsync(installerProbe, ProbeScript(versionProps, "installer-version.txt"));
        var script = Path.Combine(FindWorkspaceRoot(), "scripts", "publish-release.ps1");

        await RunPowerShellAsync(
            script,
            "-VersionProps", versionProps,
            "-PortableScript", portableProbe,
            "-InstallerScript", installerProbe,
            "-OutputRoot", _root);

        AssertVersion(versionProps, "0.4.0");
        Assert.Equal("0.4.0", (await File.ReadAllTextAsync(Path.Combine(_root, "portable-version.txt"))).Trim());
        Assert.Equal("0.4.0", (await File.ReadAllTextAsync(Path.Combine(_root, "installer-version.txt"))).Trim());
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

    private static void AssertVersion(string path, string product)
    {
        var document = XDocument.Load(path);
        Assert.Equal(product, document.Descendants("PcBridgeVersion").Single().Value);
    }

    private static async Task RunPowerShellAsync(string script, params string[] arguments)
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
        var output = await outputTask;
        var error = await errorTask;
        Assert.True(process.ExitCode == 0, $"PowerShell exit {process.ExitCode}\n{output}\n{error}");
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
