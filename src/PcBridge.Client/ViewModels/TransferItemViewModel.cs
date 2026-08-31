using PcBridge.Client.P2p;
using PcBridge.Client.Localization;
using PcBridge.Client.Services;
using PcBridge.Core.Contracts;
using PcBridge.Core.P2p;
using PcBridge.Core.Security;
using PcBridge.Core.Transfer;

namespace PcBridge.Client.ViewModels;

public sealed class TransferItemViewModel : ObservableObject
{
    private readonly ILocalizationService _localization;
    private double _percent;
    private string _speedText;
    private string _etaText;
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
        int? fileCount = null,
        ILocalizationService? localization = null)
    {
        _localization = localization ?? LocalizationService.Current;
        Id = id;
        Manifest = manifest;
        Peer = peer;
        IsIncoming = isIncoming;
        CreatedAtUtc = createdAtUtc;
        SpaceName = string.IsNullOrWhiteSpace(spaceName) ? _localization["ExistingConnection"] : spaceName;
        FileCount = Math.Max(1, fileCount ?? manifest.Files.Count);
        _statusText = statusText;
        _liveStatus = liveStatus;
        _speedText = _localization["CalculatingSpeed"];
        _etaText = _localization["CalculatingEta"];
    }

    public Guid Id { get; }
    public TransferManifestDto Manifest { get; }
    public TrustedPeerProfile Peer { get; }
    public bool IsIncoming { get; }
    public DateTimeOffset CreatedAtUtc { get; }
    public string SpaceName { get; }
    public int FileCount { get; }
    public bool IsMultiFile => FileCount > 1;
    public string BundleSummaryText => _localization.Format("BundleSummaryFormat", FileCount);
    public string FileName => Manifest.PayloadName;
    public string SizeText => PayloadPreparer.FormatBytes(Manifest.TotalBytes);
    public string CreatedText => CreatedAtUtc.ToLocalTime().ToString("yyyy.MM.dd HH:mm");
    public string DirectionText => IsIncoming
        ? _localization.Format("IncomingDirectionFormat", Peer.DisplayName, Peer.HostName, SpaceName)
        : _localization.Format("OutgoingDirectionFormat", Peer.DisplayName, Peer.HostName, SpaceName);
    public string DirectBadgeText => _localization.Format("ConnectionSpaceBadgeFormat", SpaceName);
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }
    public bool CanAccept => IsIncoming && !_terminal &&
        _liveStatus is P2pTransferStatus.Offered or P2pTransferStatus.WaitingForAcceptance;
    public bool CanReject => CanAccept;
    public bool CanCancel => !_terminal && !CanAccept;
    public string AcceptText => _localization["Accept"];
    public double Percent { get => _percent; private set => SetProperty(ref _percent, value); }
    public string SpeedText { get => _speedText; private set => SetProperty(ref _speedText, value); }
    public string EtaText { get => _etaText; private set => SetProperty(ref _etaText, value); }
    public string? SavedPath { get => _savedPath; private set => SetProperty(ref _savedPath, value); }

    public static TransferItemViewModel FromIncoming(
        TransferOffer offer,
        TrustedPeerProfile peer,
        ILocalizationService? localization = null) =>
        new(
            offer.TransferId,
            offer.Manifest,
            peer,
            true,
            offer.CreatedAtUtc,
            (localization ?? LocalizationService.Current)["IncomingApprovalPending"],
            offer.SpaceName,
            P2pTransferStatus.WaitingForAcceptance,
            localization: localization);

    public static TransferItemViewModel FromHistory(
        LocalHistoryEntry entry,
        TrustedPeerProfile peer,
        ILocalizationService? localization = null) =>
        new(
            entry.TransferId,
            new TransferManifestDto(entry.PayloadName, entry.TotalBytes, entry.Sha256, []),
            peer,
            entry.Direction == "Receive",
            entry.StartedAtUtc,
            TranslateHistoryStatus(entry.Status, localization ?? LocalizationService.Current),
            entry.SpaceName,
            fileCount: entry.FileCount,
            localization: localization)
        {
            _terminal = entry.Status is "Completed" or "Rejected" or "Cancelled" or "Failed"
        };

    public void Apply(P2pTransferChangedEventArgs change)
    {
        if (change.Progress is not null) ApplyProgress(change.Progress);
        _liveStatus = change.Status;
        StatusText = TranslateStatus(change.Status, IsIncoming, _localization);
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
            : _localization["CalculatingSpeed"];
        EtaText = progress.Eta is null
            ? _localization["CalculatingEta"]
            : _localization.Format("EtaFormat", FormatEta(progress.Eta.Value));
    }

    public void RefreshLocalization()
    {
        if (_liveStatus is { } status) StatusText = TranslateStatus(status, IsIncoming, _localization);
        OnPropertyChanged(nameof(BundleSummaryText));
        OnPropertyChanged(nameof(DirectionText));
        OnPropertyChanged(nameof(DirectBadgeText));
        OnPropertyChanged(nameof(AcceptText));
    }

    private static string TranslateStatus(P2pTransferStatus status, bool isIncoming, ILocalizationService localization) => status switch
    {
        P2pTransferStatus.Offered or P2pTransferStatus.WaitingForAcceptance =>
            isIncoming ? localization["IncomingApprovalPending"] : localization["RemoteAcceptancePending"],
        P2pTransferStatus.Accepted => localization["AcceptedPreparing"],
        P2pTransferStatus.Transferring => localization["Transferring"],
        P2pTransferStatus.Verifying => localization["VerifyingIntegrity"],
        P2pTransferStatus.Completed => localization["TransferCompleted"],
        P2pTransferStatus.Rejected => localization["Rejected"],
        P2pTransferStatus.Cancelled => localization["Cancelled"],
        _ => localization["TransferFailed"]
    };

    private static string TranslateHistoryStatus(string status, ILocalizationService localization) => status switch
    {
        "Completed" => localization["TransferCompleted"],
        "Accepted" => localization["Accepted"],
        "Rejected" => localization["Rejected"],
        "Cancelled" => localization["Cancelled"],
        "Failed" => localization["TransferFailed"],
        _ => localization["RequestHistory"]
    };

    private string FormatEta(TimeSpan eta) => eta.TotalHours >= 1
        ? _localization.Format("EtaHoursFormat", (int)eta.TotalHours, eta.Minutes)
        : eta.TotalMinutes >= 1
            ? _localization.Format("EtaMinutesFormat", (int)eta.TotalMinutes, eta.Seconds)
            : _localization.Format("EtaSecondsFormat", Math.Max(1, eta.Seconds));
}
