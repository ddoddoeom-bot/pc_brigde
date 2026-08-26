namespace PcBridge.Core.Domain;

public sealed class BridgeState
{
    public Dictionary<Guid, DeviceRecord> Devices { get; init; } = [];
    public Dictionary<Guid, PairingRecord> Pairings { get; init; } = [];
    public Dictionary<Guid, TransferRecord> Transfers { get; init; } = [];
}
