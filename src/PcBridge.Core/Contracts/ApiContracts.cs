namespace PcBridge.Core.Contracts;

public sealed record RegisterDeviceRequest(Guid DeviceId, string DeviceSecret, string DisplayName, string HostName, bool ReceiveOnly, string SessionId);
public sealed record UpdateDeviceSettingsRequest(bool ReceiveOnly, bool SoundsEnabled);
public sealed record DeviceDto(Guid Id, string DisplayName, string CurrentHostName, bool ReceiveOnly, bool IsOnline);
public sealed record JoinPairingRequest(string Code);
public sealed record PairingDto(
    Guid Id,
    string Code,
    string VerificationNumber,
    Guid InitiatorDeviceId,
    string InitiatorDeviceName,
    string InitiatorHostName,
    Guid? JoiningDeviceId,
    string? JoiningDeviceName,
    string? JoiningHostName,
    string Status,
    DateTimeOffset ExpiresAtUtc);
public sealed record TransferFileDto(string RelativePath, long Size);
public sealed record TransferManifestDto(string PayloadName, long TotalBytes, string Sha256, IReadOnlyList<TransferFileDto> Files);
public sealed record CreateTransferRequest(IReadOnlyList<Guid> RecipientDeviceIds, TransferManifestDto Manifest);
public sealed record RespondTransferRequest(bool Accept);
public sealed record CompleteTransferRequest(string Sha256);
public sealed record DeleteHistoryRequest(IReadOnlyList<Guid>? TransferIds);
public sealed record DeliveryDto(Guid RecipientDeviceId, string RecipientName, string Status, DateTimeOffset? RespondedAtUtc, DateTimeOffset? CompletedAtUtc, string? FailureReason);
public sealed record TransferDto(Guid Id, Guid SenderDeviceId, string SenderName, string SenderHostName, TransferManifestDto Manifest, DateTimeOffset CreatedAtUtc, DateTimeOffset? UploadedAtUtc, bool PayloadUploaded, IReadOnlyList<DeliveryDto> Deliveries);
public sealed record OffsetDto(long Offset);
public sealed record DeletedDto(int Count);
public sealed record ApiError(string Code, string Message);
