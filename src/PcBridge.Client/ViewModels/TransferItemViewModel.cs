using PcBridge.Client.P2p;
using PcBridge.Client.Services;
using PcBridge.Core.Contracts;
using PcBridge.Core.P2p;
using PcBridge.Core.Security;
using PcBridge.Core.Transfer;

namespace PcBridge.Client.ViewModels;

public sealed class TransferItemViewModel : ObservableObject
{
    private double _percent;
    private string _speedText = "속도 계산 중";
    private string _etaText = "예상시간 계산 중";
    private string _statusText;
    private string? _savedPath;
    private bool _terminal;
    private P2pTransferStatus? _liveStatus;

    public TransferItemViewModel(
        Guid id,
        TransferManifestDto manifest,
        TrustedPeerProfile peer,
        bool isIncoming,
        DateTimeOffset createdAtUtc,
        string statusText,
        string? spaceName = null,
        P2pTransferStatus? liveStatus = null,
        int? fileCount = null)
    {
        Id = id;
        Manifest = manifest;
        Peer = peer;
        IsIncoming = isIncoming;
        CreatedAtUtc = createdAtUtc;
        SpaceName = string.IsNullOrWhiteSpace(spaceName) ? "기존 연결" : spaceName;
        FileCount = Math.Max(1, fileCount ?? manifest.Files.Count);
        _statusText = statusText;
        _liveStatus = liveStatus;
    }

    public Guid Id { get; }
    public TransferManifestDto Manifest { get; }
    public TrustedPeerProfile Peer { get; }
    public bool IsIncoming { get; }
    public DateTimeOffset CreatedAtUtc { get; }
    public string SpaceName { get; }
    public int FileCount { get; }
    public bool IsMultiFile => FileCount > 1;
    public string BundleSummaryText => $"파일 {FileCount:N0}개 · ZIP 묶음";
    public string FileName => Manifest.PayloadName;
    public string SizeText => PayloadPreparer.FormatBytes(Manifest.TotalBytes);
    public string CreatedText => CreatedAtUtc.ToLocalTime().ToString("yyyy.MM.dd HH:mm");
    public string DirectionText => IsIncoming
        ? $"{Peer.DisplayName} ({Peer.HostName})에서 받음 · {SpaceName}"
        : $"{Peer.DisplayName} ({Peer.HostName})로 보냄 · {SpaceName}";
    public string DirectBadgeText => $"연결 공간 · {SpaceName}";
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }
    public bool CanAccept => IsIncoming && !_terminal &&
        _liveStatus is P2pTransferStatus.Offered or P2pTransferStatus.WaitingForAcceptance;
    public bool CanReject => CanAccept;
    public bool CanCancel => !_terminal && !CanAccept;
    public string AcceptText => "받기";
    public double Percent { get => _percent; private set => SetProperty(ref _percent, value); }
    public string SpeedText { get => _speedText; private set => SetProperty(ref _speedText, value); }
    public string EtaText { get => _etaText; private set => SetProperty(ref _etaText, value); }
    public string? SavedPath { get => _savedPath; private set => SetProperty(ref _savedPath, value); }

    public static TransferItemViewModel FromIncoming(
        TransferOffer offer,
        TrustedPeerProfile peer) =>
        new(
            offer.TransferId,
            offer.Manifest,
            peer,
            true,
            offer.CreatedAtUtc,
            "받기 승인 대기",
            offer.SpaceName,
            P2pTransferStatus.WaitingForAcceptance);

    public static TransferItemViewModel FromHistory(LocalHistoryEntry entry, TrustedPeerProfile peer) =>
        new(
            entry.TransferId,
            new TransferManifestDto(entry.PayloadName, entry.TotalBytes, entry.Sha256, []),
            peer,
            entry.Direction == "Receive",
            entry.StartedAtUtc,
            TranslateHistoryStatus(entry.Status),
            entry.SpaceName,
            fileCount: entry.FileCount)
        {
            _terminal = entry.Status is "Completed" or "Rejected" or "Cancelled" or "Failed"
        };

    public void Apply(P2pTransferChangedEventArgs change)
    {
        if (change.Progress is not null) ApplyProgress(change.Progress);
        _liveStatus = change.Status;
        StatusText = TranslateStatus(change.Status, IsIncoming);
        SavedPath = change.FinalPath;
        _terminal = change.Status is P2pTransferStatus.Completed or
            P2pTransferStatus.Rejected or P2pTransferStatus.Cancelled or P2pTransferStatus.Failed;
        OnPropertyChanged(nameof(CanAccept));
        OnPropertyChanged(nameof(CanReject));
        OnPropertyChanged(nameof(CanCancel));
    }

    private void ApplyProgress(TransferProgress progress)
    {
        Percent = progress.Percent;
        SpeedText = progress.BytesPerSecond > 0
            ? $"{PayloadPreparer.FormatBytes((long)progress.BytesPerSecond)}/s"
            : "속도 계산 중";
        EtaText = progress.Eta is null
            ? "예상시간 계산 중"
            : $"약 {FormatEta(progress.Eta.Value)} 남음";
    }

    private static string TranslateStatus(P2pTransferStatus status, bool isIncoming) => status switch
    {
        P2pTransferStatus.Offered or P2pTransferStatus.WaitingForAcceptance =>
            isIncoming ? "받기 승인 대기" : "상대방 수락 대기",
        P2pTransferStatus.Accepted => "수락됨 · 전송 준비",
        P2pTransferStatus.Transferring => "전송 중",
        P2pTransferStatus.Verifying => "손상 여부 확인 중",
        P2pTransferStatus.Completed => "전송 완료",
        P2pTransferStatus.Rejected => "거절됨",
        P2pTransferStatus.Cancelled => "취소됨",
        _ => "전송 실패"
    };

    private static string TranslateHistoryStatus(string status) => status switch
    {
        "Completed" => "전송 완료",
        "Accepted" => "수락됨",
        "Rejected" => "거절됨",
        "Cancelled" => "취소됨",
        "Failed" => "전송 실패",
        _ => "요청 기록"
    };

    private static string FormatEta(TimeSpan eta) => eta.TotalHours >= 1
        ? $"{(int)eta.TotalHours}시간 {eta.Minutes}분"
        : eta.TotalMinutes >= 1
            ? $"{(int)eta.TotalMinutes}분 {eta.Seconds}초"
            : $"{Math.Max(1, eta.Seconds)}초";
}
