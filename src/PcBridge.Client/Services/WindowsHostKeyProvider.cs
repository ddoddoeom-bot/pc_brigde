using Microsoft.Win32;
using PcBridge.Core.Portable;
using System.IO;
using System.Security;

namespace PcBridge.Client.Services;

public interface IHostKeyProvider
{
    string GetCurrentHostKey();
}

public sealed class WindowsHostKeyProvider : IHostKeyProvider
{
    private readonly Func<string?> _machineIdReader;

    public WindowsHostKeyProvider() : this(ReadWindowsMachineId)
    {
    }

    public WindowsHostKeyProvider(Func<string?> machineIdReader)
    {
        _machineIdReader = machineIdReader ?? throw new ArgumentNullException(nameof(machineIdReader));
    }

    public string GetCurrentHostKey()
    {
        var stableId = _machineIdReader();
        if (string.IsNullOrWhiteSpace(stableId))
        {
            stableId = $"{Environment.MachineName}|{Environment.UserDomainName}";
        }
        return HostKey.FromStableMachineId(stableId);
    }

    private static string? ReadWindowsMachineId()
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography", writable: false);
            return key?.GetValue("MachineGuid") as string;
        }
        catch (Exception exception) when (exception is SecurityException or
                                           UnauthorizedAccessException or
                                           IOException or
                                           PlatformNotSupportedException)
        {
            return null;
        }
    }
}
