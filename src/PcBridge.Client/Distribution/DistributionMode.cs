namespace PcBridge.Client.Distribution;

public enum AppDistributionKind
{
    Portable,
    Installed
}

public static class DistributionMode
{
#if PCBRIDGE_INSTALLED
    public const AppDistributionKind Current = AppDistributionKind.Installed;
    public const bool IsInstalled = true;
#else
    public const AppDistributionKind Current = AppDistributionKind.Portable;
    public const bool IsInstalled = false;
#endif
}
