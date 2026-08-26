using PcBridge.Client.P2p;
using PcBridge.Core.Security;
using System.Text.Json;

namespace PcBridge.Client.Tests;

internal sealed class FakeTrustedPeerSession : ITrustedPeerSession
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly Dictionary<Guid, TrustedPeerConnection> _connections = [];

    public Guid LocalDeviceId { get; init; } = Guid.NewGuid();
    public string LocalDisplayName { get; init; } = "집 PC";
    public string LocalHostName { get; init; } = "HOME-PC";
    public List<(Guid PeerDeviceId, string Kind, JsonElement Payload)> SentControls { get; } = [];
    public Exception? SendControlException { get; set; }

    public event EventHandler<TrustedControlMessageEventArgs>? TrustedControlMessageReceived;

    public void AddConnection(TrustedPeerProfile peer, string connectionId) =>
        _connections[peer.DeviceId] = new TrustedPeerConnection(connectionId, peer);

    public bool TryGetAuthenticatedConnection(
        Guid peerDeviceId,
        out TrustedPeerConnection connection) =>
        _connections.TryGetValue(peerDeviceId, out connection!);

    public Task SendTrustedControlAsync(
        Guid peerDeviceId,
        string kind,
        object payload,
        CancellationToken ct = default)
    {
        if (SendControlException is not null)
        {
            return Task.FromException(SendControlException);
        }
        SentControls.Add((
            peerDeviceId,
            kind,
            JsonSerializer.SerializeToElement(payload, payload.GetType(), JsonOptions)));
        return Task.CompletedTask;
    }

    public void Deliver(
        string connectionId,
        TrustedPeerProfile peer,
        string kind,
        object payload) =>
        TrustedControlMessageReceived?.Invoke(this, new TrustedControlMessageEventArgs(
            connectionId,
            peer,
            kind,
            JsonSerializer.Serialize(payload, payload.GetType(), JsonOptions)));

    public void DeliverRaw(
        string connectionId,
        TrustedPeerProfile peer,
        string kind,
        string payloadJson) =>
        TrustedControlMessageReceived?.Invoke(this, new TrustedControlMessageEventArgs(
            connectionId,
            peer,
            kind,
            payloadJson));
}
