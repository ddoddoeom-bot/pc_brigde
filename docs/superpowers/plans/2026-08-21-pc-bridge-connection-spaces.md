# PC Bridge Connection Spaces Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Ship one portable PC Bridge build in which each Windows PC owns a separate PIN-protected identity and can own one connection space while joining multiple other hosts, with independent direct-transfer decisions and unclipped WPF UI.

**Architecture:** Select runtime storage by a hashed Windows host key, then store connection-space metadata alongside the existing peer public-key trust. Pairing remains host-initiated but signs the invited space into the handshake; transfers carry and validate that relationship while retaining one direct WebRTC stream per selected recipient. The WPF ViewModel presents owned/joined spaces without making host/guest a global device mode.

**Tech Stack:** .NET 8, C# 12, WPF, WebView2, PeerJS/WebRTC DataChannel, xUnit

**Spec:** `docs/superpowers/specs/2026-08-21-pc-bridge-connection-spaces-design.md`

## Global Constraints

- Use one win-x64 self-contained portable client build; do not create per-PC executables.
- Keep STUN-only WebRTC direct transfer; do not add TURN, a file relay, a server queue, or terminal windows.
- Require explicit `받기` or `거절` before any payload bytes move.
- Require each Windows PC to create and unlock with exactly eight decimal PIN digits.
- Keep completed downloads plaintext under the executable-adjacent `다운로드` directory.
- Preserve existing downloads and a legacy profile through a recoverable migration.
- Do not add production dependencies.
- Do not commit because the user has not authorized git commits.

---

### Task 1: Host-scoped portable paths and legacy claim

**Files:**
- Create: `src/PcBridge.Core/Portable/HostKey.cs`
- Create: `src/PcBridge.Client/Services/WindowsHostKeyProvider.cs`
- Create: `src/PcBridge.Core/Security/LegacyProfileClaimService.cs`
- Modify: `src/PcBridge.Core/Portable/PortablePaths.cs`
- Test: `tests/PcBridge.Core.Tests/HostScopedPortablePathsTests.cs`
- Test: `tests/PcBridge.Core.Tests/LegacyProfileClaimServiceTests.cs`

**Interfaces:**
- Produces: `HostKey.FromStableMachineId(string): string`
- Produces: `IHostKeyProvider.GetCurrentHostKey(): string`
- Produces: `PortablePaths.CreateForHost(string baseDirectory, string hostKey): PortablePaths`
- Produces: `LegacyProfileClaimService.GetState(PortablePaths): LegacyProfileState`
- Produces: `LegacyProfileClaimService.ClaimAsync(PortablePaths, string pin, string hostKey): Task<PortableProfile>`

- [ ] **Step 1: Write the failing host-path test**

```csharp
[Fact]
public void Same_folder_uses_separate_runtime_files_for_each_windows_host()
{
    var laptop = PortablePaths.CreateForHost(_root, HostKey.FromStableMachineId("laptop-guid"));
    var academy = PortablePaths.CreateForHost(_root, HostKey.FromStableMachineId("academy-guid"));

    Assert.NotEqual(laptop.VaultFile, academy.VaultFile);
    Assert.NotEqual(laptop.HistoryFile, academy.HistoryFile);
    Assert.Equal(laptop.DownloadDirectory, academy.DownloadDirectory);
    Assert.Contains(Path.Combine(".pcbridge", "hosts"), laptop.VaultFile);
}
```

- [ ] **Step 2: Run the path test and verify RED**

Run: `dotnet test tests/PcBridge.Core.Tests/PcBridge.Core.Tests.csproj -c Release --filter HostScopedPortablePathsTests`

Expected: compile failure because `HostKey` and `CreateForHost` do not exist.

- [ ] **Step 3: Implement deterministic host keys and host-scoped paths**

```csharp
public static class HostKey
{
    public static string FromStableMachineId(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value.Trim())))[..24].ToLowerInvariant();
}

public static PortablePaths CreateForHost(string baseDirectory, string hostKey)
{
    var rootData = Path.Combine(Path.GetFullPath(baseDirectory), ".pcbridge");
    var hostData = Path.Combine(rootData, "hosts", hostKey);
    return CreateCore(baseDirectory, hostData, rootData, hostKey);
}
```

`WindowsHostKeyProvider` reads `HKLM\\SOFTWARE\\Microsoft\\Cryptography\\MachineGuid`; if unavailable it hashes `Environment.MachineName + "|" + Environment.UserDomainName`. It returns only the hash and never logs the registry value.

- [ ] **Step 4: Write and run the failing legacy-claim tests**

```csharp
[Fact]
public async Task First_host_claims_legacy_vault_but_a_different_host_cannot_clone_it()
{
    await PortableVault.CreateAsync(paths.LegacyVaultFile, "12345678", LegacyProfile());
    var claimed = await service.ClaimAsync(paths, "12345678", "laptop-key");

    Assert.Equal("laptop-key", claimed.BoundHostKey);
    Assert.True(File.Exists(paths.VaultFile));
    await Assert.ThrowsAsync<InvalidOperationException>(() =>
        service.ClaimAsync(otherHostPaths, "12345678", "academy-key"));
}
```

Run: `dotnet test tests/PcBridge.Core.Tests/PcBridge.Core.Tests.csproj -c Release --filter LegacyProfileClaimServiceTests`

Expected: compile failure because claim types do not exist.

- [ ] **Step 5: Implement atomic legacy claim and rollback**

`LegacyProfileClaimService` unlocks the root legacy vault, writes `<root>/.pcbridge/legacy-owner.json` atomically, backs the legacy vault up as `secure.dat.pre-hosts.bak`, persists `BoundHostKey` into the new host vault, and rejects a claim owned by another host key. Any failure removes only `.new` files and leaves the original vault/downloads intact.

- [ ] **Step 6: Run Task 1 tests GREEN**

Run: `dotnet test tests/PcBridge.Core.Tests/PcBridge.Core.Tests.csproj -c Release --filter "HostScopedPortablePathsTests|LegacyProfileClaimServiceTests|PortablePathsTests|PortableVaultTests"`

Expected: all selected tests pass with no warnings.

---

### Task 2: Connection-space profile model and migration

**Files:**
- Create: `src/PcBridge.Core/Security/ConnectionSpaces.cs`
- Modify: `src/PcBridge.Core/Security/PortableProfile.cs`
- Modify: `src/PcBridge.Core/Security/PortableProfileMigrator.cs`
- Test: `tests/PcBridge.Core.Tests/ConnectionSpaceProfileTests.cs`
- Modify: `tests/PcBridge.Core.Tests/PortableProfileMigrationTests.cs`

**Interfaces:**
- Produces: `ConnectionSpaceProfile(Guid SpaceId, string Name, Guid OwnerDeviceId)`
- Produces: `ConnectionSpaceRelation(Guid SpaceId, string SpaceName, Guid OwnerDeviceId)`
- Produces: `ConnectionSpaceProfiles.CreateOwnedSpace(PortableProfile, string): PortableProfile`
- Produces: `ConnectionSpaceProfiles.AddApprovedPeer(PortableProfile, TrustedPeerProfile, ConnectionSpaceProfile): PortableProfile`
- Produces: `ConnectionSpaceProfiles.HasActiveRelation(TrustedPeerProfile, Guid): bool`

- [ ] **Step 1: Write failing profile behavior tests**

```csharp
[Fact]
public void Device_can_own_one_space_and_join_two_other_hosts()
{
    var owned = ConnectionSpaceProfiles.CreateOwnedSpace(Profile("노트북"), "노트북 연결 공간");
    var joinedOnce = ConnectionSpaceProfiles.AddApprovedPeer(owned, AcademyPeer(), AcademySpace());
    var joinedTwice = ConnectionSpaceProfiles.AddApprovedPeer(joinedOnce, WifePeer(), WifeSpace());

    Assert.NotNull(joinedTwice.OwnedSpace);
    Assert.Equal(2, joinedTwice.JoinedSpaces!.Count);
}

[Fact]
public void Creating_a_second_owned_space_is_rejected()
{
    var profile = ConnectionSpaceProfiles.CreateOwnedSpace(Profile("노트북"), "첫 공간");
    Assert.Throws<InvalidOperationException>(() =>
        ConnectionSpaceProfiles.CreateOwnedSpace(profile, "둘째 공간"));
}
```

- [ ] **Step 2: Run profile tests and verify RED**

Run: `dotnet test tests/PcBridge.Core.Tests/PcBridge.Core.Tests.csproj -c Release --filter ConnectionSpaceProfileTests`

Expected: compile failure because the connection-space model is absent.

- [ ] **Step 3: Implement immutable profile helpers**

Extend `PortableProfile` with trailing optional fields so old vault JSON remains readable:

```csharp
string? BoundHostKey = null,
ConnectionSpaceProfile? OwnedSpace = null,
IReadOnlyDictionary<Guid, ConnectionSpaceProfile>? JoinedSpaces = null
```

Extend `TrustedPeerProfile` with trailing `IReadOnlyList<ConnectionSpaceRelation>? SpaceRelations = null`. `ConnectionSpaceProfiles.AddApprovedPeer` appends a relation without duplicating the same `SpaceId`, stores joined spaces when the local device is not the owner, and retains an existing verified peer key.

- [ ] **Step 4: Add legacy direct-relation migration tests**

```csharp
[Fact]
public void Existing_trusted_peer_gets_a_deterministic_legacy_relation_once()
{
    var first = PortableProfileMigrator.EnsureConnectionSpaces(profileWithTrustedPeer);
    var second = PortableProfileMigrator.EnsureConnectionSpaces(first.Profile);

    Assert.True(first.Changed);
    Assert.Single(first.Profile.TrustedPeers![peerId].SpaceRelations!);
    Assert.False(second.Changed);
}
```

- [ ] **Step 5: Implement and verify migration GREEN**

Legacy trusted peers receive a deterministic pair-specific relation named `기존 직접 연결`, derived from the ordered device IDs. Empty `JoinedSpaces` and relation collections are initialized without replacing existing identity keys or signal settings.

Run: `dotnet test tests/PcBridge.Core.Tests/PcBridge.Core.Tests.csproj -c Release --filter "ConnectionSpaceProfileTests|PortableProfileMigrationTests|PortableVaultTests"`

Expected: all selected tests pass.

---

### Task 3: Space-bound pairing and independent multi-host membership

**Files:**
- Modify: `src/PcBridge.Core/P2p/P2pProtocolMessages.cs`
- Modify: `src/PcBridge.Core/P2p/P2pPairing.cs`
- Modify: `src/PcBridge.Client/P2p/P2pSessionEvents.cs`
- Modify: `src/PcBridge.Client/P2p/P2pSessionCoordinator.cs`
- Modify: `tests/PcBridge.Core.Tests/P2pPairingTests.cs`
- Modify: `tests/PcBridge.Client.Tests/P2pSessionCoordinatorTests.cs`
- Modify: `tests/PcBridge.Client.Tests/P2pEndToEndTests.cs`

**Interfaces:**
- Changes: `P2pSessionCoordinator.CreatePairingAsync(ConnectionSpaceProfile, CancellationToken)`
- Changes: `PairingHello` includes `SpaceId`, `SpaceName`, `SpaceOwnerDeviceId`, and `IsSpaceOwner`
- Changes: `PairingRequestedEventArgs` exposes `SpaceId` and `SpaceName`

- [ ] **Step 1: Write failing signed-space handshake tests**

```csharp
[Fact]
public void Approval_signature_fails_when_the_connection_space_is_changed()
{
    var approval = P2pPairing.CreateApproval(hostIdentity, true, hostHello, guestHello);
    Assert.False(P2pPairing.VerifyApproval(
        approval, hostIdentity.Profile.PublicKeySpki,
        hostHello with { SpaceName = "변조된 공간" }, guestHello));
}

[Fact]
public void Validation_requires_the_code_creator_to_own_a_real_space()
{
    Assert.Equal("호스트 연결 공간 정보가 올바르지 않습니다.",
        P2pPairing.Validate(hostHello with { IsSpaceOwner = false }, guestHello, now));
}
```

- [ ] **Step 2: Run handshake tests RED**

Run: `dotnet test tests/PcBridge.Core.Tests/PcBridge.Core.Tests.csproj -c Release --filter P2pPairingTests`

Expected: compile failure because the handshake has no space fields.

- [ ] **Step 3: Implement protocol version 2 space transcript**

Set `P2pPairing.ProtocolVersion = 2`, namespace temporary peers as `pcbridge-pair-v2-########`, write all space fields into the signed transcript, require the initiator to be the stated owner, and preserve self-pairing/key-change checks.

- [ ] **Step 4: Write failing multi-host coordinator test**

```csharp
[Fact]
public async Task Guest_keeps_one_identity_while_joining_two_host_spaces()
{
    var afterLaptop = await CompletePairingAsync(guestProfile, laptopHostProfile.OwnedSpace!);
    var afterWife = await CompletePairingAsync(afterLaptop, wifeHostProfile.OwnedSpace!);

    Assert.Equal(guestProfile.DeviceId, afterWife.DeviceId);
    Assert.Equal(2, afterWife.JoinedSpaces!.Count);
    Assert.Contains(laptopId, afterWife.TrustedPeers!.Keys);
    Assert.Contains(wifeId, afterWife.TrustedPeers.Keys);
}
```

- [ ] **Step 5: Implement coordinator relation persistence**

The code creator supplies `Profile.OwnedSpace`; the joiner sends an empty guest context and adopts the signed host space after approval. `FinalizeTrustIfReady` calls `ConnectionSpaceProfiles.AddApprovedPeer` on each side, emits the space in request/update events, and retains multiple joined spaces without cloning the local device ID.

- [ ] **Step 6: Run pairing and end-to-end tests GREEN**

Run: `dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release --filter "P2pSessionCoordinatorTests|P2pEndToEndTests"`

Expected: approval, rejection, self-pairing, authentication retry, and two-host membership tests pass.

---

### Task 4: Space-validated transfer offers and per-target history

**Files:**
- Modify: `src/PcBridge.Core/P2p/P2pTransferProtocol.cs`
- Modify: `src/PcBridge.Core/P2p/LocalHistoryRepository.cs`
- Modify: `src/PcBridge.Client/P2p/P2pTransferCoordinator.cs`
- Modify: `src/PcBridge.Client/P2p/P2pTransferEvents.cs`
- Modify: `tests/PcBridge.Client.Tests/P2pTransferCoordinatorTests.cs`
- Modify: `tests/PcBridge.Core.Tests/LocalHistoryRepositoryTests.cs`

**Interfaces:**
- Changes: `TransferOffer` includes `SpaceId`, `SpaceName`, `SpaceOwnerDeviceId`
- Changes: `P2pTransferCoordinator.OfferAsync(TrustedPeerProfile, ConnectionSpaceRelation, PreparedPayload, CancellationToken)`
- Changes: `LocalHistoryEntry` includes nullable `SpaceId` and `SpaceName`

- [ ] **Step 1: Write failing offer validation tests**

```csharp
[Fact]
public async Task Incoming_offer_without_an_active_space_relation_is_ignored()
{
    session.Deliver("trusted", peer, P2pTransferMessageKinds.Offer,
        Offer(spaceId: Guid.NewGuid()));
    await coordinator.WaitForIdleAsync();
    Assert.Null(requested);
}

[Fact]
public async Task Decisions_for_two_hosts_are_independent()
{
    var laptop = await coordinator.OfferAsync(laptopPeer, laptopRelation, payload);
    var wife = await coordinator.OfferAsync(wifePeer, wifeRelation, payload);
    session.Deliver(laptop.ConnectionId, laptopPeer, P2pTransferMessageKinds.Decision,
        new TransferDecision(laptop.TransferId, true));
    session.Deliver(wife.ConnectionId, wifePeer, P2pTransferMessageKinds.Decision,
        new TransferDecision(wife.TransferId, false));
    Assert.Contains(changes, x => x.TransferId == laptop.TransferId && x.Status == P2pTransferStatus.Accepted);
    Assert.Contains(changes, x => x.TransferId == wife.TransferId && x.Status == P2pTransferStatus.Rejected);
}
```

- [ ] **Step 2: Run transfer tests RED**

Run: `dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release --filter P2pTransferCoordinatorTests`

Expected: compile failure because offers and histories do not carry spaces.

- [ ] **Step 3: Implement relation validation and history version 2**

Create an offer only with a relation present in the target peer. On receive, compare all three space fields with the authenticated peer's active relation before raising a request. Write the space beside every status update. Load history envelope versions 1 and 2 so old entries remain visible with `기존 직접 연결` fallback.

- [ ] **Step 4: Verify no-byte-before-acceptance and independent decisions GREEN**

Run: `dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release --filter P2pTransferCoordinatorTests`

Run: `dotnet test tests/PcBridge.Core.Tests/PcBridge.Core.Tests.csproj -c Release --filter LocalHistoryRepositoryTests`

Expected: all selected tests pass, including the existing zero-chunk-before-resume assertion.

---

### Task 5: ViewModel flows for per-PC PIN, owned/joined spaces, and multi-target status

**Files:**
- Create: `src/PcBridge.Client/ViewModels/ConnectionSpaceViewModel.cs`
- Modify: `src/PcBridge.Client/ViewModels/DeviceSelectionViewModel.cs`
- Modify: `src/PcBridge.Client/ViewModels/PairingRequestViewModel.cs`
- Modify: `src/PcBridge.Client/ViewModels/TransferItemViewModel.cs`
- Modify: `src/PcBridge.Client/ViewModels/MainViewModel.cs`
- Modify: `tests/PcBridge.Client.Tests/MainViewModelP2pTests.cs`

**Interfaces:**
- Produces: `MainViewModel.CreateOwnedSpaceAsync(string name): Task`
- Produces: `OwnedSpaceName`, `OwnedSpaceSummary`, `JoinedSpaces`, `CanCreatePairing`
- Produces: `DeviceSelectionViewModel.RelationText`, `SelectedRelation`

- [ ] **Step 1: Write failing first-run and space-view tests**

```csharp
[Theory]
[InlineData("1234567")]
[InlineData("123456789")]
[InlineData("abcd1234")]
public async Task Each_pc_registration_rejects_a_pin_that_is_not_eight_digits(string pin)
{
    await viewModel.CreateProfileAsync("학원 PC", pin, pin);
    Assert.Equal("PIN은 숫자 8자리로 입력하세요.", viewModel.ErrorMessage);
}

[Fact]
public async Task Pairing_code_creation_requires_an_owned_space_but_joining_does_not()
{
    Assert.False(viewModel.CanCreatePairing);
    await viewModel.CreateOwnedSpaceAsync("노트북 연결 공간");
    Assert.True(viewModel.CanCreatePairing);
}
```

- [ ] **Step 2: Run ViewModel tests RED**

Run: `dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release --filter MainViewModelP2pTests`

Expected: compile failure because space properties/methods are absent.

- [ ] **Step 3: Implement injectable paths and host migration state**

The public constructor obtains the current host key and calls `PortablePaths.CreateForHost`. An internal test constructor accepts `PortablePaths`, host key and transport factory. Startup state distinguishes current-host vault, claimable legacy vault, and a new-PC setup. `CreateProfileAsync` persists `BoundHostKey`; `UnlockAsync` validates the eight-digit format before vault work and claims a permitted legacy profile.

- [ ] **Step 4: Implement connection management and target relations**

Expose one owned space and many joined spaces. Disable code creation until an owned space exists. Pairing request text includes the space name. Device cards choose the single active relation automatically or preserve an explicit selected relation. `SendFilesAsync` continues to create one transfer item per selected PC and passes that device's relation to `OfferAsync`.

- [ ] **Step 5: Remove USB lock wording and verify ViewModel tests GREEN**

Use `이 PC`, `잠금`, `장치` and `현재 PC의 전송 기록` in status messages. Do not emit `USB 잠금` or `USB 장치를 잠갔습니다.`.

Run: `dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release --filter MainViewModelP2pTests`

Expected: all selected tests pass.

---

### Task 6: Responsive WPF connection-management UI

**Files:**
- Modify: `src/PcBridge.Client/MainWindow.xaml`
- Modify: `src/PcBridge.Client/MainWindow.xaml.cs`
- Modify: `src/PcBridge.Client/Styles/Theme.xaml`
- Create: `tests/PcBridge.Client.Tests/MainWindowLayoutTests.cs`
- Modify: `tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj`

**Interfaces:**
- Consumes: Task 5 ViewModel commands and properties
- Produces: first-run, lock, connection management, send, request, progress and history layouts without fixed inner content widths

- [ ] **Step 1: Write failing XAML contract tests**

```csharp
[Fact]
public void Main_window_has_no_fixed_390_or_930_content_grids_and_no_usb_lock_copy()
{
    var xaml = File.ReadAllText(SourcePath("src/PcBridge.Client/MainWindow.xaml"));
    Assert.DoesNotContain("Width=\"390\"", xaml);
    Assert.DoesNotContain("Width=\"930\"", xaml);
    Assert.DoesNotContain("USB 잠금", xaml);
    Assert.Contains("Text=\"잠금\"", xaml);
    Assert.Contains("내 연결 공간", xaml);
    Assert.Contains("참여 중인 연결 공간", xaml);
}
```

- [ ] **Step 2: Run layout tests RED**

Run: `dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release --filter MainWindowLayoutTests`

Expected: assertions fail on fixed widths and USB copy.

- [ ] **Step 3: Implement adaptive XAML**

Replace the fixed 390/930 grids with stretchable grids, wrap or stack action buttons when space is constrained, add scroll viewers to setup/lock/tab bodies, keep errors next to fields, and show owner/member badges with text. Rename `포터블 장치 만들기` to `이 PC 등록`, both `USB 잠금` controls to `잠금`, and reset copy to `이 PC 장치 초기화`.

- [ ] **Step 4: Add connection-space actions and confirmation dialogs**

Wire `내 연결 공간 만들기`, `게스트 초대 코드 만들기`, `연결 공간 참여`, `연결 해제`, and `공간 나가기`. Destructive actions use Yes/No confirmation and preserve downloads.

- [ ] **Step 5: Run layout contract and build GREEN**

Run: `dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release --filter MainWindowLayoutTests`

Run: `dotnet build src/PcBridge.Client/PcBridge.Client.csproj -c Release -warnaserror`

Expected: tests and build pass with zero warnings.

---

### Task 7: Full regression, actual rendering, documentation, and one portable artifact

**Files:**
- Modify: `README.md`
- Modify: `scripts/publish-portable.ps1` only if verification reveals it does not preserve host-scoped data
- Output: `artifacts/PCBridge-Portable/PCBridge.exe`
- Output: `artifacts/PCBridge-Portable/P2pAssets/*`

**Interfaces:**
- Consumes: all prior tasks
- Produces: verified portable package and user instructions for notebook/wife/academy topology

- [ ] **Step 1: Update the usage guide**

Document per-PC first-run PINs, creating one owned connection space, joining multiple hosts with separate codes, independent accept/reject, host-scoped `.pcbridge/hosts`, legacy claim behavior, and the fact that guest is not a lower transfer permission.

- [ ] **Step 2: Run all automated tests**

Run: `dotnet test PcBridge.slnx -c Release --no-restore`

Expected: every Core, Client, and retained Server regression test passes with zero warnings.

- [ ] **Step 3: Exercise three-device in-process integration**

Run the end-to-end test that creates notebook and wife owned spaces, joins one academy identity to both, approves each separately, sends one deterministic payload to both, accepts on one target and rejects on the other, and verifies per-device history isolation.

Expected: academy keeps one device ID/two joined spaces; notebook and wife observe only their request/status.

- [ ] **Step 4: Render and inspect the WPF app**

Launch a clean test copy without a terminal. Inspect setup, lock, device/send, incoming, progress, history, settings and connection-management views at 900×640 and normal desktop size. Repeat with Windows scaling evidence at 100%, 125%, and 150% where the environment allows; at minimum verify WPF device-independent bounds and capture actual screenshots at the smallest layout. Confirm keyboard focus, tab order, long-name wrapping, approval/receive buttons, and absence of clipped boxes or console errors.

- [ ] **Step 5: Publish exactly one clean portable package**

Run: `powershell -ExecutionPolicy Bypass -File scripts/publish-portable.ps1`

Expected: `artifacts/PCBridge-Portable` contains `PCBridge.exe`, `P2pAssets/engine.html`, `peerjs.min.js`, license and manual; no relay executable, server executable, terminal launcher or pre-created host identity is added. Existing standard artifact `.pcbridge` and downloads remain preserved by the script.

- [ ] **Step 6: Verify the exact artifact**

Check SHA-256, required files, absence of `PCBridge.Relay.exe`, absence of a listening relay port, and launch the exact published executable. Run a clean-copy first-registration smoke test and an existing-vault migration smoke test without deleting the user's current download files.
