namespace PcBridge.Client.Localization;

public sealed class ConnectionCopy(ILocalizationService localization)
{
    private readonly ILocalizationService _localization =
        localization ?? throw new ArgumentNullException(nameof(localization));

    public string ConnectedPcs => _localization["ConnectedPcs"];
    public string ConnectPc => _localization["ConnectPc"];
    public string DisconnectPc => _localization["DisconnectPc"];
    public string AdvancedConnectionManagement => _localization["AdvancedConnectionManagement"];
}
