using PcBridge.Client.P2p;
using PcBridge.Client.ViewModels;
using PcBridge.Core.Contracts;
using PcBridge.Core.Security;

namespace PcBridge.Client.Tests;

public sealed class TransferItemViewModelTests
{
    [Fact]
    public void Multiple_file_manifest_exposes_a_visible_zip_bundle_summary()
    {
        var manifest = new TransferManifestDto(
            "수업자료.zip",
            30,
            new string('A', 64),
            [new TransferFileDto("수업자료.hwp", 10), new TransferFileDto("사진.png", 20)]);
        var peer = new TrustedPeerProfile(
            Guid.NewGuid(),
            "학원 PC",
            "ACADEMY-PC",
            "public-key",
            "peer-id");
        var item = new TransferItemViewModel(
            Guid.NewGuid(),
            manifest,
            peer,
            false,
            DateTimeOffset.UtcNow,
            "상대방 수락 대기",
            liveStatus: P2pTransferStatus.WaitingForAcceptance);

        var isMultiFile = typeof(TransferItemViewModel).GetProperty("IsMultiFile");
        var bundleSummary = typeof(TransferItemViewModel).GetProperty("BundleSummaryText");

        Assert.NotNull(isMultiFile);
        Assert.NotNull(bundleSummary);
        Assert.True(Assert.IsType<bool>(isMultiFile.GetValue(item)));
        Assert.Equal("파일 2개 · ZIP 묶음", bundleSummary.GetValue(item));
    }
}
