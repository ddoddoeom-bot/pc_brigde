using PcBridge.Core.Contracts;
using PcBridge.Core.Transfer;

namespace PcBridge.Core.P2p;

public static class P2pProtocolLimits
{
    public const int MaximumControlMessageCharacters = 1024 * 1024;
    public const int MaximumManifestFiles = 100_000;
    public const int MaximumRelativePathCharacters = 1024;
    public const int MaximumCancellationReasonCharacters = 1024;
    private const int MaximumKindCharacters = 64;
    private const int MaximumDisplayNameCharacters = 128;
    private const int MaximumHostNameCharacters = 255;
    private const int MaximumSpaceNameCharacters = 128;

    public static void ValidateControlMessage(string kind, string payloadJson)
    {
        if (string.IsNullOrWhiteSpace(kind) || kind.Length > MaximumKindCharacters)
        {
            throw new InvalidDataException("P2P 메시지 종류가 올바르지 않습니다.");
        }
        if (string.IsNullOrWhiteSpace(payloadJson) ||
            payloadJson.Length > MaximumControlMessageCharacters)
        {
            throw new InvalidDataException("P2P 메시지가 비어 있거나 허용 크기를 초과했습니다.");
        }
    }

    public static void ValidateOffer(TransferOffer offer)
    {
        ArgumentNullException.ThrowIfNull(offer);
        if (offer.TransferId == Guid.Empty || offer.SenderDeviceId == Guid.Empty)
        {
            throw new InvalidDataException("전송 요청 식별자가 올바르지 않습니다.");
        }
        ValidateText(offer.SenderName, MaximumDisplayNameCharacters, "보낸 PC 이름");
        ValidateText(offer.SenderHostName, MaximumHostNameCharacters, "보낸 호스트 이름");
        if (!string.IsNullOrEmpty(offer.SpaceName))
        {
            ValidateText(offer.SpaceName, MaximumSpaceNameCharacters, "연결 공간 이름");
        }

        ValidateManifest(offer.Manifest);
    }

    public static void ValidateManifest(TransferManifestDto? manifest)
    {
        if (manifest is null) throw new InvalidDataException("전송 파일 정보가 없습니다.");
        TransferFilePolicy.ValidateReceivedFileName(manifest.PayloadName);
        if (manifest.TotalBytes < 0)
        {
            throw new InvalidDataException("전송 파일 크기가 올바르지 않습니다.");
        }
        if (manifest.Sha256.Length != 64 ||
            manifest.Sha256.Any(character => !Uri.IsHexDigit(character)))
        {
            throw new InvalidDataException("전송 파일 SHA-256 값이 올바르지 않습니다.");
        }
        if (manifest.Files is null ||
            manifest.Files.Count is <= 0 or > MaximumManifestFiles)
        {
            throw new InvalidDataException($"전송 파일 목록은 1~{MaximumManifestFiles:N0}개여야 합니다.");
        }

        foreach (var file in manifest.Files)
        {
            if (file is null || file.Size < 0)
            {
                throw new InvalidDataException("전송 파일 항목이 올바르지 않습니다.");
            }
            ValidateRelativePath(file.RelativePath);
        }
    }

    public static void ValidateCancellationReason(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason) ||
            reason.Length > MaximumCancellationReasonCharacters)
        {
            throw new InvalidDataException("전송 취소 사유가 비어 있거나 허용 길이를 초과했습니다.");
        }
    }

    private static void ValidateRelativePath(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) ||
            relativePath.Length > MaximumRelativePathCharacters ||
            Path.IsPathRooted(relativePath))
        {
            throw new InvalidDataException("전송 파일의 상대 경로가 올바르지 않습니다.");
        }

        var segments = relativePath.Split(['/', '\\'], StringSplitOptions.None);
        if (segments.Any(segment =>
            string.IsNullOrWhiteSpace(segment) ||
            segment is "." or ".." ||
            segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
        {
            throw new InvalidDataException("전송 파일의 상대 경로가 올바르지 않습니다.");
        }
    }

    private static void ValidateText(string value, int maximumCharacters, string label)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > maximumCharacters)
        {
            throw new InvalidDataException($"{label}이 비어 있거나 허용 길이를 초과했습니다.");
        }
    }
}
