using System.Diagnostics;
using System.Text.Json;

namespace PcBridge.Client.Tests;

public sealed class ReleaseSbomScriptTests : IDisposable
{
    private readonly string _outputDirectory = Path.Combine(
        Path.GetTempPath(),
        $"pcbridge-sbom-{Guid.NewGuid():N}");

    [Fact]
    public async Task Generator_creates_a_cyclonedx_1_5_bom_for_the_release_and_packages()
    {
        Directory.CreateDirectory(_outputDirectory);
        var root = FindWorkspaceRoot();
        var output = Path.Combine(_outputDirectory, "pcbridge.cdx.json");
        var result = await RunPowerShellAsync(
            Path.Combine(root, "scripts", "generate-sbom.ps1"),
            "-WorkspaceRoot", root,
            "-OutputPath", output);

        Assert.Equal(0, result.ExitCode);
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(output));
        var rootElement = document.RootElement;
        Assert.Equal("CycloneDX", rootElement.GetProperty("bomFormat").GetString());
        Assert.Equal("1.5", rootElement.GetProperty("specVersion").GetString());
        Assert.Equal("PC Bridge", rootElement.GetProperty("metadata").GetProperty("component").GetProperty("name").GetString());
        Assert.Equal("1.0.0", rootElement.GetProperty("metadata").GetProperty("component").GetProperty("version").GetString());

        var components = rootElement.GetProperty("components").EnumerateArray().ToArray();
        Assert.Contains(components, component => component.GetProperty("name").GetString() == "Microsoft.Web.WebView2");
        Assert.Equal(
            components.Length,
            components.Select(component => component.GetProperty("purl").GetString()).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    public void Dispose()
    {
        if (Directory.Exists(_outputDirectory)) Directory.Delete(_outputDirectory, recursive: true);
    }

    private static async Task<(int ExitCode, string Output)> RunPowerShellAsync(string script, params string[] arguments)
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
            ?? throw new InvalidOperationException("PowerShell test process could not start.");
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
        return (process.ExitCode, await outputTask + await errorTask);
    }

    private static string FindWorkspaceRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "PcBridge.slnx"))) return directory.FullName;
            directory = directory.Parent;
        }
        throw new DirectoryNotFoundException("PC Bridge workspace was not found.");
    }
}
