using PcBridge.Client.Services;
using PcBridge.Core.Portable;

namespace PcBridge.Client.Tests;

public sealed class WindowsHostKeyProviderTests
{
    [Fact]
    public void Provider_hashes_the_machine_identifier_instead_of_exposing_it()
    {
        const string machineId = "private-windows-machine-guid";
        var provider = new WindowsHostKeyProvider(() => machineId);

        var hostKey = provider.GetCurrentHostKey();

        Assert.Equal(HostKey.FromStableMachineId(machineId), hostKey);
        Assert.DoesNotContain("private", hostKey, StringComparison.OrdinalIgnoreCase);
    }
}
