using PcBridge.Client.Services;
using System.Drawing;
using System.Drawing.Imaging;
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
    public void Client_manifest_and_installer_share_the_1_0_1_distribution_version()
    {
        var root = FindWorkspaceRoot();
        var clientProject = XDocument.Load(Path.Combine(root, "src", "PcBridge.Client", "PcBridge.Client.csproj"));
        var manifest = XDocument.Load(Path.Combine(root, "src", "PcBridge.Client", "app.manifest"));
        var installer = XDocument.Load(Path.Combine(root, "installer", "PcBridge.Installer", "Package.wxs"));

        Assert.Equal("1.0.1", clientProject.Descendants("Version").Single().Value);
        Assert.Equal("1.0.1.0", manifest.Descendants().Single(element => element.Name.LocalName == "assemblyIdentity").Attribute("version")?.Value);
        Assert.Equal("1.0.1", installer.Descendants().Single(element => element.Name.LocalName == "Package").Attribute("Version")?.Value);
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
