using System.Security.Cryptography;
using System.Text;
using PcBridge.Core.Domain;
using PcBridge.Server.Storage;

namespace PcBridge.Server;

public sealed class BridgeHost
{
    public BridgeHost(JsonBridgeRepository repository, PayloadStore payloads, BridgeState state)
    {
        Repository = repository;
        Payloads = payloads;
        State = state;
        Service = new BridgeService(state, new RandomCodeGenerator());
    }

    public BridgeState State { get; }
    public BridgeService Service { get; }
    public JsonBridgeRepository Repository { get; }
    public PayloadStore Payloads { get; }

    public Result<DeviceRecord> Register(Guid id, string secret, string displayName, string hostName, bool receiveOnly, string sessionId, DateTimeOffset now)
    {
        var secretHash = HashSecret(secret);
        if (State.Devices.TryGetValue(id, out var existing))
        {
            if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(existing.SecretHash), Convert.FromHexString(secretHash)))
            {
                return Result<DeviceRecord>.Fail(BridgeError.Unauthorized, "장치 인증정보가 일치하지 않습니다.");
            }

            if (!string.IsNullOrWhiteSpace(existing.ActiveSessionId) && existing.ActiveSessionId != sessionId && now - existing.LastSeenUtc < TimeSpan.FromSeconds(20))
            {
                return Result<DeviceRecord>.Fail(BridgeError.Conflict, "동일한 포터블 장치가 이미 다른 PC에서 실행 중입니다.");
            }
        }

        var result = Service.RegisterDevice(id, secretHash, displayName, hostName, receiveOnly, now);
        if (result.IsSuccess)
        {
            result.Value!.ActiveSessionId = sessionId;
        }

        return result;
    }

    public Result<DeviceRecord> Authenticate(HttpRequest request, DateTimeOffset now)
    {
        if (!Guid.TryParse(request.Headers["X-Device-Id"], out var id) || string.IsNullOrWhiteSpace(request.Headers["X-Device-Token"]) || string.IsNullOrWhiteSpace(request.Headers["X-Session-Id"]))
        {
            return Result<DeviceRecord>.Fail(BridgeError.Unauthorized, "장치 인증 헤더가 없습니다.");
        }

        if (!State.Devices.TryGetValue(id, out var device))
        {
            return Result<DeviceRecord>.Fail(BridgeError.Unauthorized, "등록되지 않은 장치입니다.");
        }

        var suppliedHash = HashSecret(request.Headers["X-Device-Token"]!);
        if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(device.SecretHash), Convert.FromHexString(suppliedHash)) || device.ActiveSessionId != request.Headers["X-Session-Id"])
        {
            return Result<DeviceRecord>.Fail(BridgeError.Unauthorized, "장치 인증에 실패했습니다.");
        }

        device.LastSeenUtc = now;
        return Result<DeviceRecord>.Ok(device);
    }

    public Task SaveAsync(CancellationToken cancellationToken = default) => Repository.SaveAsync(State, cancellationToken);

    private static string HashSecret(string secret) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
}
