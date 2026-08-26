using PcBridge.Core.Security;

namespace PcBridge.Core.Tests;

public sealed class ConnectionSpaceProfileTests
{
    [Fact]
    public void Device_can_own_one_space_and_join_two_other_hosts()
    {
        var laptop = Profile("노트북");
        var academy = Peer("학원 PC");
        var wife = Peer("와이프 PC");
        var owned = ConnectionSpaceProfiles.CreateOwnedSpace(laptop, "노트북 연결 공간");
        var academySpace = new ConnectionSpaceProfile(Guid.NewGuid(), "학원 연결 공간", academy.DeviceId);
        var wifeSpace = new ConnectionSpaceProfile(Guid.NewGuid(), "와이프 연결 공간", wife.DeviceId);

        var joinedOnce = ConnectionSpaceProfiles.AddApprovedPeer(owned, academy, academySpace);
        var joinedTwice = ConnectionSpaceProfiles.AddApprovedPeer(joinedOnce, wife, wifeSpace);

        Assert.NotNull(joinedTwice.OwnedSpace);
        Assert.Equal("노트북 연결 공간", joinedTwice.OwnedSpace.Name);
        Assert.Equal(2, joinedTwice.JoinedSpaces!.Count);
        Assert.Equal(2, joinedTwice.TrustedPeers!.Count);
        Assert.True(ConnectionSpaceProfiles.HasActiveRelation(
            joinedTwice.TrustedPeers[academy.DeviceId], academySpace.SpaceId));
        Assert.True(ConnectionSpaceProfiles.HasActiveRelation(
            joinedTwice.TrustedPeers[wife.DeviceId], wifeSpace.SpaceId));
    }

    [Fact]
    public void Creating_a_second_owned_space_is_rejected()
    {
        var profile = ConnectionSpaceProfiles.CreateOwnedSpace(Profile("노트북"), "첫 공간");

        var error = Assert.Throws<InvalidOperationException>(() =>
            ConnectionSpaceProfiles.CreateOwnedSpace(profile, "둘째 공간"));

        Assert.Contains("이미", error.Message);
    }

    [Fact]
    public void Reapproving_the_same_space_does_not_duplicate_the_relation()
    {
        var host = Profile("노트북");
        var guest = Peer("학원 PC");
        var owned = ConnectionSpaceProfiles.CreateOwnedSpace(host, "노트북 공간");

        var first = ConnectionSpaceProfiles.AddApprovedPeer(owned, guest, owned.OwnedSpace!);
        var second = ConnectionSpaceProfiles.AddApprovedPeer(first, guest, owned.OwnedSpace!);

        Assert.Single(second.TrustedPeers![guest.DeviceId].SpaceRelations!);
        Assert.Empty(second.JoinedSpaces!);
    }

    [Fact]
    public void Existing_device_id_with_a_changed_key_is_not_merged_into_a_space()
    {
        var host = ConnectionSpaceProfiles.CreateOwnedSpace(Profile("노트북"), "노트북 공간");
        var original = Peer("학원 PC");
        var trusted = ConnectionSpaceProfiles.AddApprovedPeer(host, original, host.OwnedSpace!);
        var changed = original with { PublicKeySpki = "changed-key", StablePeerId = "changed-peer" };

        Assert.Throws<InvalidOperationException>(() =>
            ConnectionSpaceProfiles.AddApprovedPeer(trusted, changed, host.OwnedSpace!));
    }

    [Fact]
    public void Leaving_one_host_space_preserves_the_other_host_relationship()
    {
        var guest = Profile("학원 PC");
        var laptop = Peer("노트북");
        var wife = Peer("와이프 PC");
        var laptopSpace = new ConnectionSpaceProfile(Guid.NewGuid(), "노트북 공간", laptop.DeviceId);
        var wifeSpace = new ConnectionSpaceProfile(Guid.NewGuid(), "와이프 공간", wife.DeviceId);
        var joined = ConnectionSpaceProfiles.AddApprovedPeer(
            ConnectionSpaceProfiles.AddApprovedPeer(guest, laptop, laptopSpace),
            wife,
            wifeSpace);

        var leftLaptop = ConnectionSpaceProfiles.RemoveRelation(
            joined,
            laptop.DeviceId,
            laptopSpace.SpaceId);

        Assert.DoesNotContain(laptopSpace.SpaceId, leftLaptop.JoinedSpaces!.Keys);
        Assert.Contains(wifeSpace.SpaceId, leftLaptop.JoinedSpaces.Keys);
        Assert.DoesNotContain(laptop.DeviceId, leftLaptop.TrustedPeers!.Keys);
        Assert.Contains(wife.DeviceId, leftLaptop.TrustedPeers.Keys);
    }

    private static PortableProfile Profile(string name) => new(
        Guid.NewGuid(),
        "secret",
        name,
        string.Empty,
        false,
        true,
        TrustedPeers: new Dictionary<Guid, TrustedPeerProfile>());

    private static TrustedPeerProfile Peer(string name) => new(
        Guid.NewGuid(),
        name,
        name.Replace(" ", "-").ToUpperInvariant(),
        $"key-{name}",
        $"peer-{name}");
}
