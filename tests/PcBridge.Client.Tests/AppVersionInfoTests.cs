using PcBridge.Client.Distribution;
using System.Reflection;
using System.Reflection.Emit;

namespace PcBridge.Client.Tests;

public sealed class AppVersionInfoTests
{
    [Fact]
    public void Display_text_keeps_patch_version_and_removes_build_metadata()
    {
        var assembly = CreateAssemblyWithInformationalVersion("2.3.4+abc123");

        Assert.Equal("버전 2.3.4", AppVersionInfo.GetDisplayText(assembly));
    }

    [Fact]
    public void Display_text_returns_safe_fallback_for_an_invalid_version()
    {
        var assembly = CreateAssemblyWithInformationalVersion("not-a-version");

        Assert.Equal("버전 정보 없음", AppVersionInfo.GetDisplayText(assembly));
    }

    private static Assembly CreateAssemblyWithInformationalVersion(string version)
    {
        var assembly = AssemblyBuilder.DefineDynamicAssembly(
            new AssemblyName($"PcBridge.Version.Test.{Guid.NewGuid():N}"),
            AssemblyBuilderAccess.Run);
        var constructor = typeof(AssemblyInformationalVersionAttribute)
            .GetConstructor([typeof(string)])!;
        assembly.SetCustomAttribute(new CustomAttributeBuilder(constructor, [version]));
        return assembly;
    }
}
