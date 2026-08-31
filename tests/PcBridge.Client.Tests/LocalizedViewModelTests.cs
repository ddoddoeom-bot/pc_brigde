using PcBridge.Client.Localization;
using PcBridge.Client.P2p;
using PcBridge.Client.Services;
using PcBridge.Client.ViewModels;
using PcBridge.Core.Contracts;
using PcBridge.Core.Security;

namespace PcBridge.Client.Tests;

public sealed class LocalizedViewModelTests
{
    [Fact]
    public void Device_and_transfer_cards_use_the_selected_English_culture()
    {
        var localization = new LocalizationService("en-US");
        var deviceId = Guid.NewGuid();
        var relation = new ConnectionSpaceRelation(Guid.NewGuid(), "Home", deviceId);
        var peer = new TrustedPeerProfile(deviceId, "Laptop", "LAPTOP", "key", "peer", [relation]);
        var device = new DeviceSelectionViewModel(peer, localization);
        var transfer = new TransferItemViewModel(
            Guid.NewGuid(),
            new TransferManifestDto("bundle.zip", 30, new string('a', 64),
                [new TransferFileDto("one.txt", 10), new TransferFileDto("two.txt", 20)]),
            peer,
            false,
            DateTimeOffset.UtcNow,
            localization["RemoteAcceptancePending"],
            relation.SpaceName,
            P2pTransferStatus.WaitingForAcceptance,
            localization: localization);

        Assert.Equal("Offline", device.PresenceText);
        Assert.Equal("Home · Host", device.RelationText);
        Assert.Equal("2 files · ZIP bundle", transfer.BundleSummaryText);
        Assert.Equal("Waiting for recipient", transfer.StatusText);
    }

    [Fact]
    public void Preparation_progress_uses_the_selected_English_culture()
    {
        var viewModel = new PayloadPreparationViewModel(new LocalizationService("en-US"));

        viewModel.Begin(1, 2);
        viewModel.Update(new PayloadPreparationProgress(
            PayloadPreparationStage.Compressing,
            "lesson/video.mp4",
            25 * 1024 * 1024,
            100 * 1024 * 1024,
            1,
            4));

        Assert.Equal("Compressing ZIP", viewModel.Title);
        Assert.Equal("1/4 complete", viewModel.FileCountText);
        Assert.Equal("Recipient 1/2", viewModel.RecipientText);
    }
}
