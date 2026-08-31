using System.Diagnostics;
using System.Xml.Linq;

namespace PcBridge.Client.Tests;

public sealed class StorePackageScriptTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        $"pcbridge-store-package-{Guid.NewGuid():N}");

    [Fact]
    public async Task Store_submission_rejects_missing_partner_center_identity_before_packaging()
    {
        Directory.CreateDirectory(_root);
        var result = await RunAsync("-OutputRoot", _root, "-StoreSubmission");

        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("PackageName", result.Output, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(_root, "PCBridge.msix")));
    }

    [Fact]
    public async Task Prepared_package_uses_injected_identity_and_four_part_product_version()
    {
        Directory.CreateDirectory(_root);
        var published = Path.Combine(_root, "published");
        Directory.CreateDirectory(Path.Combine(published, "P2pAssets"));
        await File.WriteAllBytesAsync(Path.Combine(published, "PCBridge.exe"), [0x4d, 0x5a]);
        await File.WriteAllTextAsync(Path.Combine(published, "P2pAssets", "PEERJS-LICENSE.txt"), "license");
        var makeAppx = Path.Combine(_root, "fake-makeappx.ps1");
        await File.WriteAllTextAsync(makeAppx, "param($verb,$directoryFlag,$directory,$packageFlag,$package,$overwrite) Set-Content -LiteralPath $package -Value 'fake-msix' -NoNewline");

        var result = await RunAsync(
            "-OutputRoot", _root,
            "-PackageName", "12345Ddoddoeom.PCBridge",
            "-Publisher", "CN=01234567-89ab-cdef-0123-456789abcdef",
            "-PublisherDisplayName", "Ddoddoeom",
            "-StoreRevision", "7",
            "-PublishedClientDirectory", published,
            "-MakeAppxPath", makeAppx);

        Assert.True(result.ExitCode == 0, $"PowerShell exit {result.ExitCode}\n{result.Output}");
        var manifest = XDocument.Load(Path.Combine(_root, ".pcbridge-store-stage", "AppxManifest.xml"));
        var identity = manifest.Root!.Elements().Single(element => element.Name.LocalName == "Identity");
        Assert.Equal("12345Ddoddoeom.PCBridge", identity.Attribute("Name")?.Value);
        Assert.Equal("CN=01234567-89ab-cdef-0123-456789abcdef", identity.Attribute("Publisher")?.Value);
        Assert.Equal("1.0.0.7", identity.Attribute("Version")?.Value);
        Assert.True(File.Exists(Path.Combine(_root, "PCBridge.msix")));
        Assert.True(File.Exists(Path.Combine(_root, "PCBridge.msix.sha256")));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private static async Task<(int ExitCode, string Output)> RunAsync(params string[] arguments)
    {
        var script = Path.Combine(FindWorkspaceRoot(), "scripts", "publish-store.ps1");
        var startInfo = new ProcessStartInfo("powershell.exe")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var value in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", script }.Concat(arguments))
            startInfo.ArgumentList.Add(value);
        using var process = Process.Start(startInfo)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
        return (process.ExitCode, await stdout + await stderr);
    }

    private static string FindWorkspaceRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "PcBridge.slnx"))) return directory.FullName;
            directory = directory.Parent;
        }
        throw new DirectoryNotFoundException();
    }
}
