using System.Security.Cryptography;

namespace PcBridge.Core.Domain;

public enum BridgeError
{
    None,
    NotFound,
    Unauthorized,
    Conflict,
    PairingExpired,
    InvalidState,
    NotTrusted,
    ReceiveOnly,
    AcceptanceRequired,
    HashMismatch,
    InvalidRequest
}

public sealed record Result<T>(bool IsSuccess, T? Value, BridgeError Error, string? Message)
{
    public static Result<T> Ok(T value) => new(true, value, BridgeError.None, null);
    public static Result<T> Fail(BridgeError error, string message) => new(false, default, error, message);
}

public interface ICodeGenerator
{
    string PairingCode();
    string VerificationNumber();
}

public sealed class RandomCodeGenerator : ICodeGenerator
{
    public string PairingCode() => RandomNumberGenerator.GetInt32(0, 100_000_000).ToString("D8");
    public string VerificationNumber() => RandomNumberGenerator.GetInt32(0, 10_000).ToString("D4");
}

public sealed class DeviceRecord
{
    public Guid Id { get; init; }
    public string SecretHash { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string CurrentHostName { get; set; } = string.Empty;
    public bool ReceiveOnly { get; set; }
    public bool SoundsEnabled { get; set; } = true;
    public DateTimeOffset LastSeenUtc { get; set; }
    public string? ActiveSessionId { get; set; }
    public HashSet<Guid> TrustedDeviceIds { get; init; } = [];
}

public enum PairingStatus
{
    Created,
    AwaitingApproval,
    Approved,
    Rejected,
    Expired
}

public sealed class PairingRecord
{
    public Guid Id { get; init; }
    public string Code { get; init; } = string.Empty;
    public string VerificationNumber { get; init; } = string.Empty;
    public Guid InitiatorDeviceId { get; init; }
    public Guid? JoiningDeviceId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; init; }
    public DateTimeOffset ExpiresAtUtc { get; init; }
    public PairingStatus Status { get; set; }
}

public sealed record TransferFile(string RelativePath, long Size);

public sealed record TransferManifest(
    string PayloadName,
    long TotalBytes,
    string Sha256,
    IReadOnlyList<TransferFile> Files);

public enum DeliveryStatus
{
    Pending,
    Accepted,
    Rejected,
    Ready,
    Completed,
    Failed,
    Cancelled
}

public sealed class DeliveryRecord
{
    public Guid RecipientDeviceId { get; init; }
    public DeliveryStatus Status { get; set; } = DeliveryStatus.Pending;
    public DateTimeOffset? RespondedAtUtc { get; set; }
    public DateTimeOffset? CompletedAtUtc { get; set; }
    public string? FailureReason { get; set; }
}

public sealed class TransferRecord
{
    public Guid Id { get; init; }
    public Guid SenderDeviceId { get; init; }
    public string SenderHostName { get; init; } = string.Empty;
    public TransferManifest Manifest { get; init; } = new(string.Empty, 0, string.Empty, []);
    public DateTimeOffset CreatedAtUtc { get; init; }
    public DateTimeOffset? UploadedAtUtc { get; set; }
    public bool PayloadUploaded { get; set; }
    public Dictionary<Guid, DeliveryRecord> Deliveries { get; init; } = [];
}
