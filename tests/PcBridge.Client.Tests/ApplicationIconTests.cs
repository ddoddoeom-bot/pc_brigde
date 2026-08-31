using PcBridge.Client.Services;
using PcBridge.Client.Distribution;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Xml.Linq;

namespace PcBridge.Client.Tests;

public sealed class ApplicationIconTests
{
    [Fact]
    public void Tray_icon_loader_returns_the_pc_bridge_icon_instead_of_the_windows_generic_icon()
    {
        using var productIcon = BridgeIconLoader.Load();
        using var genericIcon = (Icon)SystemIcons.Application.Clone();

        Assert.Equal(new Size(32, 32), productIcon.Size);
        Assert.NotEqual(ToPng(genericIcon), ToPng(productIcon));
    }

    [Fact]
    public void Built_client_executable_contains_the_pc_bridge_icon()
    {
        var executable = Path.Combine(AppContext.BaseDirectory, "PCBridge.exe");
        Assert.True(File.Exists(executable), $"클라이언트 실행 파일이 없습니다: {executable}");

        using var executableIcon = Icon.ExtractAssociatedIcon(executable);
        using var genericIcon = (Icon)SystemIcons.Application.Clone();

        Assert.NotNull(executableIcon);
        Assert.NotEqual(ToPng(genericIcon), ToPng(executableIcon));
    }

    [Fact]
    public void Approved_icon_uses_landscape_monitors_and_a_yellow_connector()
    {
        var root = FindWorkspaceRoot();
        var previewPath = Path.Combine(
            root,
            "src",
            "PcBridge.Client",
            "Assets",
            "PCBridge.Icon.Preview.png");
        using var preview = new Bitmap(previewPath);

        Assert.Equal(Color.FromArgb(255, 255, 201, 40), preview.GetPixel(128, 106));
        Assert.Equal(Color.White.ToArgb(), preview.GetPixel(48, 88).ToArgb());
        Assert.Equal(Color.White.ToArgb(), preview.GetPixel(208, 88).ToArgb());
        Assert.Equal(0, preview.GetPixel(0, 0).A);
    }

    [Fact]
    public void Client_assembly_and_installer_consume_the_shared_product_version()
    {
        var root = FindWorkspaceRoot();
        var sharedProps = XDocument.Load(Path.Combine(root, "Directory.Build.props"));
        var clientProject = XDocument.Load(Path.Combine(root, "src", "PcBridge.Client", "PcBridge.Client.csproj"));
        var manifest = XDocument.Load(Path.Combine(root, "src", "PcBridge.Client", "app.manifest"));
        var installer = XDocument.Load(Path.Combine(root, "installer", "PcBridge.Installer", "Package.wxs"));
        var installerProject = XDocument.Load(Path.Combine(root, "installer", "PcBridge.Installer", "PcBridge.Installer.wixproj"));
        var assembly = typeof(BridgeIconLoader).Assembly;
        var informationalVersion = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;
        var productVersion = Version.Parse(sharedProps.Descendants("PcBridgeVersion").Single().Value);

        Assert.Empty(clientProject.Descendants("Version"));
        Assert.Equal(new Version(productVersion.Major, productVersion.Minor, productVersion.Build, 0), assembly.GetName().Version);
        Assert.Equal(productVersion.ToString(), informationalVersion);
        Assert.Equal("0.0.0.0", manifest.Descendants().Single(element => element.Name.LocalName == "assemblyIdentity").Attribute("version")?.Value);
        Assert.Equal("$(var.ProductVersion)", installer.Descendants().Single(element => element.Name.LocalName == "Package").Attribute("Version")?.Value);
        Assert.Contains("ProductVersion=$(PcBridgeInstallerVersion)", installerProject.Descendants("DefineConstants").Single().Value, StringComparison.Ordinal);
    }

    [Fact]
    public void Application_manifest_declares_per_monitor_v2_dpi_awareness()
    {
        var root = FindWorkspaceRoot();
        var project = XDocument.Load(Path.Combine(root, "src", "PcBridge.Client", "PcBridge.Client.csproj"));

        Assert.Contains(project.Descendants(), element =>
            element.Name.LocalName == "ApplicationHighDpiMode" &&
            element.Value == "PerMonitorV2");
    }

    [Fact]
    public void Settings_version_text_is_derived_from_assembly_metadata()
    {
        var assembly = typeof(BridgeIconLoader).Assembly;
        var version = assembly.GetName().Version!;
        Assert.Equal($"버전 {version.Major}.{version.Minor}.{version.Build}", AppVersionInfo.GetDisplayText(assembly));
    }

    [Fact]
    public async Task Installer_version_scheme_migration_stays_above_legacy_without_enabling_downgrades()
    {
        var root = FindWorkspaceRoot();
        var installer = XDocument.Load(Path.Combine(root, "installer", "PcBridge.Installer", "Package.wxs"));
        var installerProjectPath = Path.Combine(root, "installer", "PcBridge.Installer", "PcBridge.Installer.wixproj");
        var installerVersionText = await GetMsBuildPropertyAsync(installerProjectPath, "PcBridgeInstallerVersion");
        var latestLegacyInstallerVersion = new Version(1, 0, 2);
        var majorUpgrade = installer.Descendants().Single(element => element.Name.LocalName == "MajorUpgrade");

        Assert.False(string.IsNullOrWhiteSpace(installerVersionText));
        Assert.True(Version.Parse(installerVersionText) > latestLegacyInstallerVersion);
        Assert.NotEqual("yes", majorUpgrade.Attribute("AllowDowngrades")?.Value);
    }

    private static async Task<string> GetMsBuildPropertyAsync(string projectPath, string propertyName)
    {
        var startInfo = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add("msbuild");
        startInfo.ArgumentList.Add(projectPath);
        startInfo.ArgumentList.Add("-nologo");
        startInfo.ArgumentList.Add($"-getProperty:{propertyName}");

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("MSBuild 속성 확인 프로세스를 시작하지 못했습니다.");
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
        var output = (await outputTask).Trim();
        var error = await errorTask;
        Assert.True(process.ExitCode == 0, $"MSBuild exit {process.ExitCode}\n{output}\n{error}");
        return output;
    }

    private static byte[] ToPng(Icon icon)
    {
        using var bitmap = icon.ToBitmap();
        using var output = new MemoryStream();
        bitmap.Save(output, ImageFormat.Png);
        return output.ToArray();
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
