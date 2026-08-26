# PC Bridge Portable Direct P2P Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking. Multi-agent execution is disabled for this workspace, so execute inline with review checkpoints.

**Goal:** Replace the localhost/file-relay architecture with direct WebRTC data-channel transfers between approved portable PC identities.

**Architecture:** A hidden WebView2 instance runs the vendored PeerJS 1.5.5 client, uses PeerServer Cloud only for SDP/ICE signaling, and rejects TURN/relay candidates. C# owns identity, pairing approval, files, resumable offsets, history, progress, and UI; WebView2 owns PeerJS connections and moves binary chunks through shared buffers.

**Tech Stack:** .NET 8, WPF, Microsoft.Web.WebView2 1.0.4129.50, PeerJS 1.5.5, WebRTC RTCDataChannel, ECDSA P-256, SHA-256, xUnit 2.5.3.

**Spec:** `docs/superpowers/specs/2026-08-21-pc-bridge-direct-p2p-design.md`

## Global Constraints

- Windows 10/11 win-x64 portable output; no installer, service, terminal window, or registry identity.
- Actual file bytes may travel only over a verified non-`relay` WebRTC candidate pair.
- Configure STUN only; never configure TURN and never fall back to server file relay.
- PeerServer receives only PeerJS signaling. File metadata is sent after the direct data channel opens; file bytes are never sent to PeerServer.
- Receiver approval is mandatory before the first file chunk.
- Completed downloads remain plaintext under `다운로드/`; WebRTC DTLS transport encryption is retained.
- Preserve existing `.pcbridge/secure.dat` and `다운로드/` during profile migration and publishing.
- Existing server-managed trust cannot silently become P2P trust; devices pair once again to exchange public keys.
- All authored text/code edits use `apply_patch`; vendored PeerJS distribution assets may be copied mechanically from the pinned npm package.
- Do not commit, create branches, or delete user data. End each task with `git diff --check` and targeted tests as the review checkpoint.

---

### Task 1: Portable P2P identity and profile migration

**Files:**
- Create: `src/PcBridge.Core/P2p/P2pIdentity.cs`
- Create: `src/PcBridge.Core/P2p/Base32.cs`
- Create: `src/PcBridge.Core/Security/PortableProfileMigrator.cs`
- Modify: `src/PcBridge.Core/Security/PortableProfile.cs`
- Modify: `src/PcBridge.Core/Portable/PortablePaths.cs`
- Test: `tests/PcBridge.Core.Tests/P2pIdentityTests.cs`
- Test: `tests/PcBridge.Core.Tests/PortableProfileMigrationTests.cs`
- Modify test: `tests/PcBridge.Core.Tests/PortablePathsTests.cs`

**Interfaces:**
- Consumes: existing `PortableProfile`, `PortableVault`, and `PortablePaths`.
- Produces:
  - `P2pIdentityProfile(string PublicKeySpki, string PrivateKeyPkcs8, string StablePeerId)`
  - `TrustedPeerProfile(Guid DeviceId, string DisplayName, string HostName, string PublicKeySpki, string StablePeerId)`
  - `P2pSettings(string SignalServerUrl)` with default `https://0.peerjs.com`
  - `P2pIdentity.Create()`, `Sign(ReadOnlySpan<byte>)`, `Verify(...)`, `GetStablePeerId(...)`
  - `PortableProfileMigrator.EnsureP2pIdentity(PortableProfile)` returning `(PortableProfile Profile, bool Changed)`
  - `PortablePaths.HistoryFile` and `PortablePaths.WebViewDataDirectory`.

- [ ] **Step 1: Write failing identity tests**

```csharp
[Fact]
public void Create_generates_stable_peer_id_and_verifiable_signature()
{
    var identity = P2pIdentity.Create();
    var data = "pcbridge-handshake"u8.ToArray();
    var signature = identity.Sign(data);

    Assert.StartsWith("pcbridge-v1-", identity.Profile.StablePeerId);
    Assert.True(P2pIdentity.Verify(identity.Profile.PublicKeySpki, data, signature));
    Assert.False(P2pIdentity.Verify(identity.Profile.PublicKeySpki, "changed"u8, signature));
}

[Fact]
public void Stable_peer_id_is_derived_from_public_key()
{
    var identity = P2pIdentity.Create();
    Assert.Equal(identity.Profile.StablePeerId,
        P2pIdentity.GetStablePeerId(identity.Profile.PublicKeySpki));
}
```

- [ ] **Step 2: Run the identity tests and verify RED**

Run: `dotnet test tests/PcBridge.Core.Tests/PcBridge.Core.Tests.csproj -c Release --filter FullyQualifiedName~P2pIdentityTests`

Expected: compile failure because `PcBridge.Core.P2p.P2pIdentity` does not exist.

- [ ] **Step 3: Implement Base32 and ECDSA identity**

Use `ECDsa.Create(ECCurve.NamedCurves.nistP256)`, export PKCS#8/SPKI as Base64, sign with `HashAlgorithmName.SHA256`, and derive `StablePeerId` from the lowercase unpadded Base32 SHA-256 of decoded SPKI bytes. Reject malformed keys with `CryptographicException`.

```csharp
public sealed record P2pIdentityProfile(
    string PublicKeySpki,
    string PrivateKeyPkcs8,
    string StablePeerId);

public sealed class P2pIdentity
{
    public P2pIdentityProfile Profile { get; }
    public static P2pIdentity Create();
    public static P2pIdentity FromProfile(P2pIdentityProfile profile);
    public byte[] Sign(ReadOnlySpan<byte> data);
    public static bool Verify(string publicKeySpki, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature);
    public static string GetStablePeerId(string publicKeySpki);
}
```

- [ ] **Step 4: Run identity tests and verify GREEN**

Run the Step 2 command. Expected: all `P2pIdentityTests` pass.

- [ ] **Step 5: Write failing profile migration and paths tests**

```csharp
[Fact]
public void EnsureP2pIdentity_preserves_legacy_profile_and_adds_identity_once()
{
    var legacy = new PortableProfile(Guid.NewGuid(), "secret", "집 PC",
        "http://localhost:5084", false, true);

    var first = PortableProfileMigrator.EnsureP2pIdentity(legacy);
    var second = PortableProfileMigrator.EnsureP2pIdentity(first.Profile);

    Assert.True(first.Changed);
    Assert.False(second.Changed);
    Assert.Equal(legacy.DeviceId, first.Profile.DeviceId);
    Assert.Equal(legacy.DisplayName, first.Profile.DisplayName);
    Assert.NotNull(first.Profile.P2pIdentity);
    Assert.Equal(first.Profile.P2pIdentity, second.Profile.P2pIdentity);
    Assert.Empty(first.Profile.TrustedPeers!);
    Assert.Equal("https://0.peerjs.com", first.Profile.P2pSettings!.SignalServerUrl);
}
```

Extend `PortablePathsTests` to assert:

```csharp
Assert.Equal(Path.Combine(root, ".pcbridge", "history.json"), paths.HistoryFile);
Assert.Equal(Path.Combine(root, ".pcbridge", "webview"), paths.WebViewDataDirectory);
```

- [ ] **Step 6: Run migration tests and verify RED**

Run: `dotnet test tests/PcBridge.Core.Tests/PcBridge.Core.Tests.csproj -c Release --filter "FullyQualifiedName~PortableProfileMigrationTests|FullyQualifiedName~PortablePathsTests"`

Expected: compile failures for new profile fields and path properties.

- [ ] **Step 7: Add backward-compatible profile fields and migrator**

Append optional positional fields so vault JSON created by the current build still deserializes:

```csharp
public sealed record PortableProfile(
    Guid DeviceId,
    string DeviceSecret,
    string DisplayName,
    string ServerUrl,
    bool ReceiveOnly,
    bool SoundsEnabled,
    IReadOnlyDictionary<Guid, string>? PendingPayloads = null,
    P2pIdentityProfile? P2pIdentity = null,
    IReadOnlyDictionary<Guid, TrustedPeerProfile>? TrustedPeers = null,
    P2pSettings? P2pSettings = null);
```

`EnsureP2pIdentity` must preserve every legacy field, create an identity only when missing, normalize null dictionaries to an empty dictionary, and set only the default signal URL when settings are missing.

- [ ] **Step 8: Run migration tests, vault regression, and diff check**

Run:

```powershell
dotnet test tests/PcBridge.Core.Tests/PcBridge.Core.Tests.csproj -c Release --filter "FullyQualifiedName~PortableProfileMigrationTests|FullyQualifiedName~PortablePathsTests|FullyQualifiedName~PortableVaultTests"
git diff --check
```

Expected: selected tests pass; no whitespace errors.

---

### Task 2: Signed pairing handshake and direct-only ICE policy

**Files:**
- Create: `src/PcBridge.Core/P2p/P2pPairing.cs`
- Create: `src/PcBridge.Core/P2p/P2pProtocolMessages.cs`
- Create: `src/PcBridge.Core/P2p/DirectIcePolicy.cs`
- Test: `tests/PcBridge.Core.Tests/P2pPairingTests.cs`
- Test: `tests/PcBridge.Core.Tests/DirectIcePolicyTests.cs`

**Interfaces:**
- Consumes: `P2pIdentityProfile` and `P2pIdentity` from Task 1.
- Produces:
  - `P2pPairing.CreateCode(Func<int>)`, `CreatePairingPeerId(string)`, `GetVerificationNumber(PairingHello, PairingHello)`
  - `PairingHello`, `PairingApproval`, and `AuthenticatedHello` protocol records
  - `DirectIcePolicy.StunUrls`, `ValidateCandidateType(string)`, and `ValidateIceServerUrl(string)`.

- [ ] **Step 1: Write failing pairing tests**

```csharp
[Fact]
public void Pairing_code_is_eight_digits_and_peer_id_is_namespaced()
{
    var code = P2pPairing.CreateCode(() => 42);
    Assert.Equal("00000042", code);
    Assert.Equal("pcbridge-pair-v1-00000042", P2pPairing.CreatePairingPeerId(code));
}

[Fact]
public void Both_sides_compute_the_same_four_digit_verification_number()
{
    var initiator = Hello("A", "nonce-a");
    var joiner = Hello("B", "nonce-b");
    var left = P2pPairing.GetVerificationNumber(initiator, joiner);
    var right = P2pPairing.GetVerificationNumber(initiator, joiner);
    Assert.Matches("^[0-9]{4}$", left);
    Assert.Equal(left, right);
}
```

Also test invalid code characters/length, expired `ExpiresAtUtc`, altered signed transcript, and self-pairing with the same device ID or public key.

- [ ] **Step 2: Run pairing tests and verify RED**

Run: `dotnet test tests/PcBridge.Core.Tests/PcBridge.Core.Tests.csproj -c Release --filter FullyQualifiedName~P2pPairingTests`

Expected: compile failure because the pairing types do not exist.

- [ ] **Step 3: Implement deterministic handshake transcript**

Build a length-prefixed binary transcript in the fixed order `initiator` then `joiner`: protocol version, device ID, display name, host name, public key, nonce, and expiry ticks. Calculate the four-digit number as `bigEndianUInt32(SHA256(transcript)[0..4]) % 10000`, formatted `D4`. Sign the transcript digest with each long-term identity.

```csharp
public sealed record PairingHello(
    int ProtocolVersion,
    Guid DeviceId,
    string DisplayName,
    string HostName,
    string PublicKeySpki,
    string Nonce,
    DateTimeOffset ExpiresAtUtc);

public sealed record PairingApproval(
    Guid ApproverDeviceId,
    bool Accepted,
    string TranscriptSignature);
```

- [ ] **Step 4: Run pairing tests and verify GREEN**

Run the Step 2 command. Expected: all pairing tests pass.

- [ ] **Step 5: Write failing direct-only ICE tests**

```csharp
[Theory]
[InlineData("host")]
[InlineData("srflx")]
[InlineData("prflx")]
public void Direct_candidate_types_are_allowed(string type) =>
    Assert.Null(DirectIcePolicy.ValidateCandidateType(type));

[Fact]
public void Relay_candidate_is_rejected() =>
    Assert.Equal("중계 없는 직접 연결만 허용됩니다.",
        DirectIcePolicy.ValidateCandidateType("relay"));

[Theory]
[InlineData("turn:turn.example.com")]
[InlineData("turns:turn.example.com")]
public void Turn_urls_are_rejected(string url) =>
    Assert.Throws<ArgumentException>(() => DirectIcePolicy.ValidateIceServerUrl(url));
```

- [ ] **Step 6: Run ICE tests and verify RED**

Run: `dotnet test tests/PcBridge.Core.Tests/PcBridge.Core.Tests.csproj -c Release --filter FullyQualifiedName~DirectIcePolicyTests`

Expected: compile failure because `DirectIcePolicy` does not exist.

- [ ] **Step 7: Implement STUN-only policy**

Expose exactly `stun:stun.l.google.com:19302` as the initial default. Accept `host`, `srflx`, and `prflx`; reject `relay`, unknown candidate types, `turn:` and `turns:` URLs. Keep policy in Core so both UI and WebView host validate the same values.

- [ ] **Step 8: Run targeted tests and diff check**

Run:

```powershell
dotnet test tests/PcBridge.Core.Tests/PcBridge.Core.Tests.csproj -c Release --filter "FullyQualifiedName~P2pPairingTests|FullyQualifiedName~DirectIcePolicyTests"
git diff --check
```

Expected: all selected tests pass.

---

### Task 3: Local history and resumable direct-transfer protocol

**Files:**
- Create: `src/PcBridge.Core/P2p/P2pTransferProtocol.cs`
- Create: `src/PcBridge.Core/P2p/LocalHistoryRepository.cs`
- Create: `src/PcBridge.Core/P2p/DirectTransferSession.cs`
- Test: `tests/PcBridge.Core.Tests/P2pTransferProtocolTests.cs`
- Test: `tests/PcBridge.Core.Tests/LocalHistoryRepositoryTests.cs`

**Interfaces:**
- Consumes: existing `TransferManifestDto`, `TransferFileDto`, and `TransferProgress`.
- Produces:
  - control messages `TransferOffer`, `TransferDecision`, `TransferResume`, `TransferChunkHeader`, `TransferAck`, `TransferCompleted`, `TransferCancelled`
  - `DirectTransferSession` state transitions that reject chunks before acceptance and track confirmed offsets
  - `LocalHistoryEntry` and atomic `LocalHistoryRepository.LoadAsync/AppendAsync/DeleteAllAsync`.

- [ ] **Step 1: Write failing transfer state tests**

```csharp
[Fact]
public void Chunk_before_receiver_acceptance_is_rejected()
{
    var session = DirectTransferSession.CreateIncoming(Offer(totalBytes: 131072));
    var error = session.AcceptChunk(new TransferChunkHeader(session.Id, 0, 0, 65536));
    Assert.Equal("파일 수락 전에는 데이터를 받을 수 없습니다.", error);
}

[Fact]
public void Resume_uses_last_disk_confirmed_offset()
{
    var session = DirectTransferSession.CreateIncoming(Offer(totalBytes: 8 * 1024 * 1024));
    session.Accept();
    session.RecordDiskWrite(4 * 1024 * 1024);
    Assert.Equal(4 * 1024 * 1024, session.CreateResume().Offset);
}
```

Add tests for out-of-order sequence, offset beyond total, mismatched transfer ID/hash, completed/cancelled terminal states, and 64 KiB maximum chunks.

- [ ] **Step 2: Run state tests and verify RED**

Run: `dotnet test tests/PcBridge.Core.Tests/PcBridge.Core.Tests.csproj -c Release --filter FullyQualifiedName~P2pTransferProtocolTests`

Expected: compile failure for missing direct-transfer types.

- [ ] **Step 3: Implement protocol records and session state machine**

Use string discriminator values in JSON (`transfer-offer`, `transfer-decision`, `transfer-resume`, `transfer-ack`, `transfer-complete`, `transfer-cancel`). Enforce `ChunkSize = 64 * 1024` and `AckInterval = 4 * 1024 * 1024`. A receiver transitions `Offered -> Accepted -> Receiving -> Verifying -> Completed`; reject and cancel are terminal.

- [ ] **Step 4: Run state tests and verify GREEN**

Run the Step 2 command. Expected: all transfer protocol tests pass.

- [ ] **Step 5: Write failing local history tests**

```csharp
[Fact]
public async Task Repository_keeps_only_local_participation_and_delete_all_preserves_downloads()
{
    var paths = PortablePaths.Create(_temp.Path);
    var repository = new LocalHistoryRepository(paths.HistoryFile);
    await repository.AppendAsync(Entry("file.txt"));
    File.WriteAllText(Path.Combine(paths.DownloadDirectory, "file.txt"), "content");

    Assert.Single(await repository.LoadAsync());
    await repository.DeleteAllAsync();

    Assert.Empty(await repository.LoadAsync());
    Assert.True(File.Exists(Path.Combine(paths.DownloadDirectory, "file.txt")));
}
```

Also verify atomic `.new` replacement, malformed JSON produces a clear `InvalidDataException`, and no absolute source path is serialized.

- [ ] **Step 6: Run history tests and verify RED**

Run: `dotnet test tests/PcBridge.Core.Tests/PcBridge.Core.Tests.csproj -c Release --filter FullyQualifiedName~LocalHistoryRepositoryTests`

Expected: compile failure because `LocalHistoryRepository` does not exist.

- [ ] **Step 7: Implement atomic local history**

Serialize a versioned envelope:

```csharp
public sealed record LocalHistoryEntry(
    Guid TransferId,
    Guid PeerDeviceId,
    string PeerDisplayName,
    string PayloadName,
    long TotalBytes,
    string Sha256,
    string Direction,
    string Status,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset? AcceptedAtUtc,
    DateTimeOffset? CompletedAtUtc);
```

Write `history.json.new`, flush, then `File.Move(..., overwrite: true)`. Serialize only payload name, never a full local path.

- [ ] **Step 8: Run Core P2P tests and diff check**

Run:

```powershell
dotnet test tests/PcBridge.Core.Tests/PcBridge.Core.Tests.csproj -c Release --filter "FullyQualifiedName~P2p|FullyQualifiedName~LocalHistory"
git diff --check
```

Expected: all selected tests pass.

---

### Task 4: Hidden WebView2 PeerJS transport and direct-path proof

**Files:**
- Modify: `src/PcBridge.Client/PcBridge.Client.csproj`
- Create: `src/PcBridge.Client/P2p/IP2pTransport.cs`
- Create: `src/PcBridge.Client/P2p/P2pTransportModels.cs`
- Create: `src/PcBridge.Client/P2p/WebView2P2pTransport.cs`
- Create: `src/PcBridge.Client/P2pAssets/engine.html`
- Vendor: `src/PcBridge.Client/P2pAssets/peerjs.min.js`
- Vendor: `src/PcBridge.Client/P2pAssets/PEERJS-LICENSE.txt`
- Create project: `tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj`
- Create: `tests/PcBridge.Client.Tests/P2pTransportContractTests.cs`
- Create: `tests/PcBridge.Client.Tests/P2pEngineSecurityTests.cs`
- Modify: `PcBridge.slnx`

**Interfaces:**
- Consumes: `DirectIcePolicy` and protocol records from Tasks 2-3.
- Produces:

```csharp
public interface IP2pTransport : IAsyncDisposable
{
    event EventHandler<P2pConnectionChangedEventArgs>? ConnectionChanged;
    event EventHandler<P2pControlMessageEventArgs>? ControlMessageReceived;
    event EventHandler<P2pChunkEventArgs>? ChunkReceived;
    Task StartAsync(nint parentWindow, P2pTransportOptions options, CancellationToken ct = default);
    Task RegisterPeerAsync(string peerId, CancellationToken ct = default);
    Task ConnectAsync(string connectionId, string remotePeerId, CancellationToken ct = default);
    Task SendControlAsync(string connectionId, object message, CancellationToken ct = default);
    Task SendChunkAsync(string connectionId, Guid transferId, long sequence, long offset, ReadOnlyMemory<byte> data, CancellationToken ct = default);
    Task CloseConnectionAsync(string connectionId, CancellationToken ct = default);
}
```

`P2pConnectionChangedEventArgs` includes `ConnectionId`, `RemotePeerId`, `State`, `LocalCandidateType`, `RemoteCandidateType`, and `ErrorMessage`.

- [ ] **Step 1: Add Client test project and write failing transport contract tests**

The test project targets `net8.0-windows`, references Client/Core, and uses the same xUnit package versions as Core tests.

```csharp
[Fact]
public void Default_transport_options_are_peerjs_cloud_and_stun_only()
{
    var options = P2pTransportOptions.Default;
    Assert.Equal("0.peerjs.com", options.SignalHost);
    Assert.Equal(443, options.SignalPort);
    Assert.True(options.Secure);
    Assert.All(options.IceServerUrls, url => Assert.StartsWith("stun:", url));
    Assert.DoesNotContain(options.IceServerUrls, url => url.StartsWith("turn", StringComparison.OrdinalIgnoreCase));
}
```

- [ ] **Step 2: Run contract tests and verify RED**

Run: `dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release --filter FullyQualifiedName~P2pTransportContractTests`

Expected: compile failure for missing transport types.

- [ ] **Step 3: Pin WebView2 and vendor PeerJS**

Add:

```xml
<PackageReference Include="Microsoft.Web.WebView2" Version="1.0.4129.50" />
<Content Include="P2pAssets\**\*" CopyToOutputDirectory="PreserveNewest" CopyToPublishDirectory="PreserveNewest" />
```

Fetch PeerJS without install scripts:

```powershell
npm pack peerjs@1.5.5 --ignore-scripts
```

Extract `package/dist/peerjs.min.js` and `package/LICENSE` into the two vendored paths, then remove only the generated tarball/extraction directory after validating their resolved paths are inside the workspace. Record package version and upstream URL in `PEERJS-LICENSE.txt` without modifying the license body.

- [ ] **Step 4: Implement transport models and hidden controller initialization**

`WebView2P2pTransport.StartAsync` must:

1. Check `CoreWebView2Environment.GetAvailableBrowserVersionString()`.
2. Create the environment under `PortablePaths.WebViewDataDirectory`.
3. Create a hidden `CoreWebView2Controller` for the supplied WPF HWND, set `IsVisible = false`, and bounds to `1x1`.
4. Disable context menus, DevTools, browser accelerator keys, status bar, dialogs, external navigation, new windows, permission prompts, and downloads.
5. Navigate only to the local `engine.html`; reject every other navigation URI.
6. Wait for an `engine-ready` message before returning.

- [ ] **Step 5: Implement engine.html and shared-buffer protocol**

Create Peer instances with:

```javascript
new Peer(peerId, {
  host: options.signalHost,
  port: options.signalPort,
  path: options.signalPath,
  secure: options.secure,
  config: {
    iceServers: options.iceServerUrls.map(urls => ({ urls })),
    iceTransportPolicy: "all"
  }
});
```

Do not provide `turn:`/`turns:` URLs. After connection open, call `RTCPeerConnection.getStats()`, find the nominated/succeeded candidate pair, and report both candidate types. Close the connection when either is `relay` or cannot be validated. Set PeerJS data connection `reliable: true`, `serialization: "binary"`.

Use `chrome.webview.sharedbufferreceived` for C#→JS chunks. Copy each received shared buffer into an owned `ArrayBuffer`, release the shared buffer, and call `connection.send({ kind:"chunk", transferId, sequence, offset, bytes })`. For JS→C#, copy the received `ArrayBuffer` into one of four host-provided writable shared-buffer slots, then post only metadata JSON to C#.

- [ ] **Step 6: Add executable engine security tests**

```csharp
[Fact]
public async Task Engine_rejects_turn_configuration_before_registering_a_peer()
{
    await using var harness = await P2pEngineHarness.StartAsync();
    var result = await harness.ConfigureAsync(P2pTransportOptions.Default with
    {
        IceServerUrls = ["turn:turn.example.com"]
    });

    Assert.Equal("configuration-rejected", result.State);
    Assert.Equal("중계 없는 직접 연결만 허용됩니다.", result.ErrorMessage);
    Assert.Empty(harness.RegisteredPeerIds);
}
```

Add a second real-engine test that starts local `engine.html`, waits for `engine-ready`, attempts navigation to `https://example.com`, and asserts `WebView2P2pTransport` cancels it while its source remains the local engine URI. The harness owns the hidden HWND/controller and cleanup; production classes do not gain test-only methods.

- [ ] **Step 7: Run contract/asset tests and verify GREEN**

Run: `dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release --filter "FullyQualifiedName~P2pTransportContractTests|FullyQualifiedName~P2pEngineSecurityTests"`

Expected: selected tests pass.

- [ ] **Step 8: Run an internet signaling/direct-path probe**

Create a test-only helper inside `P2pTransportContractTests` that opens two transports with two random peer IDs and two WebView2 controllers under separate temporary user-data folders. Connect them through PeerServer Cloud, exchange a 1 MiB deterministic byte sequence, and assert:

```csharp
Assert.NotEqual("relay", leftResult.LocalCandidateType);
Assert.NotEqual("relay", leftResult.RemoteCandidateType);
Assert.Equal(expectedSha256, receivedSha256);
```

Gate it with `[Trait("Category", "Internet")]`; execute explicitly in this session:

`dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release --filter "Category=Internet"`

Expected: two PeerJS registrations, direct non-relay candidate pair, matching SHA-256. If this fails, stop implementation and diagnose the external dependency before continuing.

- [ ] **Step 9: Run project tests and diff check**

Run:

```powershell
dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release --filter "Category!=Internet"
git diff --check
```

Expected: all offline client tests pass.

---

### Task 5: Pairing and trusted-peer session coordinator

**Files:**
- Create: `src/PcBridge.Client/P2p/P2pSessionCoordinator.cs`
- Create: `src/PcBridge.Client/P2p/P2pSessionEvents.cs`
- Create: `tests/PcBridge.Client.Tests/FakeP2pTransport.cs`
- Test: `tests/PcBridge.Client.Tests/P2pSessionCoordinatorTests.cs`

**Interfaces:**
- Consumes: `IP2pTransport`, `P2pIdentity`, `P2pPairing`, and `PortableProfile`.
- Produces:
  - `StartAsync(profile, parentWindow)`, `CreatePairingAsync()`, `JoinPairingAsync(code)`, `ApprovePairingAsync(requestId)`, `RejectPairingAsync(requestId)`
  - events `PairingRequested`, `PairingUpdated`, `PeerPresenceChanged`, and `ProfileChanged`
  - signed trusted-session handshake before any transfer control messages are accepted.

- [ ] **Step 1: Write failing coordinator tests with a real fake transport**

```csharp
[Fact]
public async Task Joining_code_requires_initiator_approval_before_saving_trust()
{
    var transport = new FakeP2pTransport();
    var coordinator = CreateCoordinator(transport, "집 PC");
    await coordinator.StartAsync(Profile("집 PC"), 1);
    var code = await coordinator.CreatePairingAsync();

    transport.DeliverPairingHello(code.ConnectionId, RemoteHello("학원 PC"));
    Assert.Empty(coordinator.Profile.TrustedPeers!);

    await coordinator.ApprovePairingAsync(code.RequestId);
    Assert.Contains(coordinator.Profile.TrustedPeers!, pair => pair.Value.DisplayName == "학원 PC");
}
```

Add tests for matching verification number, rejection, expiration, self-pairing, signature mismatch, public-key change, and messages from untrusted connections.

- [ ] **Step 2: Run coordinator tests and verify RED**

Run: `dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release --filter FullyQualifiedName~P2pSessionCoordinatorTests`

Expected: compile failure because coordinator/events do not exist.

- [ ] **Step 3: Implement pairing orchestration**

Keep a dictionary keyed by `connectionId` containing role, local/remote hello, transcript, expiry, and approval state. Persist trust only after direct candidate validation, transcript signature validation, identical verification derivation, and local approval. Raise `ProfileChanged` with an immutable profile copy; the caller saves it with `PortableVault.CreateAsync` using the active unlock PIN.

- [ ] **Step 4: Implement stable peer presence and signed session hello**

Register the local stable peer ID after unlock. For trusted peers, accept only `AuthenticatedHello` containing device ID, nonce, timestamp within two minutes, and an ECDSA signature from the stored public key. Presence retries use 5, 15, and 30 seconds, then remain `Offline` until user refresh or an incoming connection.

- [ ] **Step 5: Run coordinator tests and diff check**

Run:

```powershell
dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release --filter FullyQualifiedName~P2pSessionCoordinatorTests
git diff --check
```

Expected: all coordinator tests pass.

---

### Task 6: Direct file-transfer coordinator, resume, hash, and progress

**Files:**
- Refactor: `src/PcBridge.Client/Services/TransferEngine.cs`
- Create: `src/PcBridge.Client/Services/PayloadPreparer.cs`
- Create: `src/PcBridge.Client/P2p/P2pTransferCoordinator.cs`
- Create: `src/PcBridge.Client/P2p/PartialTransferStore.cs`
- Test: `tests/PcBridge.Client.Tests/PayloadPreparerTests.cs`
- Test: `tests/PcBridge.Client.Tests/P2pTransferCoordinatorTests.cs`

**Interfaces:**
- Consumes: approved/trusted connections from Task 5, transfer protocol from Task 3, `IP2pTransport`, `PortablePaths`, `LocalHistoryRepository`, and `TransferRateEstimator`.
- Produces:
  - `PrepareAsync(paths)` independent of a server API
  - `OfferAsync(peer, preparedPayload)`, `AcceptAsync(transferId)`, `RejectAsync(transferId)`, `CancelAsync(transferId)`, `RetryAsync(transferId)`
  - events for incoming request, progress, accepted, completed, failed, and cancelled.

- [ ] **Step 1: Write failing payload-preparation tests**

Move the current file/folder preparation behavior behind:

```csharp
public sealed class PayloadPreparer(PortablePaths paths)
{
    public Task<PreparedPayload> PrepareAsync(IReadOnlyList<string> selectedPaths, CancellationToken ct = default);
}
```

Tests must cover one file, multiple files ZIP, a folder ZIP with relative paths, SHA-256, and no dependency on `BridgeApiClient`.

- [ ] **Step 2: Run payload tests and verify RED**

Run: `dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release --filter FullyQualifiedName~PayloadPreparerTests`

Expected: compile failure because `PayloadPreparer` does not exist.

- [ ] **Step 3: Extract payload preparation without changing behavior**

Move `PrepareAsync`, `CreateArchive`, `AddFile`, and `FormatBytes` from `TransferEngine` into `PayloadPreparer`. Keep existing transfer tests green until server classes are removed in Task 9.

- [ ] **Step 4: Write failing direct-transfer tests**

```csharp
[Fact]
public async Task Sender_does_not_send_chunk_until_receiver_accepts()
{
    var transport = new FakeP2pTransport();
    var coordinator = CreateTransferCoordinator(transport);
    var offer = await coordinator.OfferAsync(TrustedPeer(), PreparedFile(131072));

    Assert.Empty(transport.SentChunks);
    transport.DeliverControl(offer.ConnectionId, new TransferDecision(offer.TransferId, true));
    await coordinator.WaitForIdleAsync();
    Assert.NotEmpty(transport.SentChunks);
}
```

Add tests for 64 KiB boundaries, 8 MiB buffered cap, 4 MiB acknowledgements, resume from partial length, cancellation, source file missing on retry, insufficient space, hash mismatch preserving `.partial`, successful atomic move, collision naming, progress/ETA, and local history entries on both directions.

- [ ] **Step 5: Run direct-transfer tests and verify RED**

Run: `dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release --filter FullyQualifiedName~P2pTransferCoordinatorTests`

Expected: compile failure because direct-transfer coordinator/store do not exist.

- [ ] **Step 6: Implement partial store and transfer coordinator**

`PartialTransferStore` maps transfer IDs to `.pcbridge/temp/<id>.partial`, validates free space/file system before acceptance, writes only the expected sequence/offset, flushes before acknowledging, and computes SHA-256 after total bytes arrive. Hash mismatch keeps the partial file and sets status `Failed`; completion moves to `TransferFilePolicy.GetAvailablePath`.

Sender reads exactly 64 KiB per shared buffer, pauses when transport buffered amount reaches 8 MiB, and resumes below 2 MiB. Persist sender source path only inside the PIN-encrypted `PendingPayloads`; remove it after terminal completion/cancel.

- [ ] **Step 7: Run transfer tests and diff check**

Run:

```powershell
dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release --filter "FullyQualifiedName~PayloadPreparerTests|FullyQualifiedName~P2pTransferCoordinatorTests"
git diff --check
```

Expected: all selected tests pass.

---

### Task 7: WPF ViewModel and UI migration to P2P

**Files:**
- Modify: `src/PcBridge.Client/ViewModels/MainViewModel.cs`
- Modify: `src/PcBridge.Client/ViewModels/DeviceSelectionViewModel.cs`
- Modify: `src/PcBridge.Client/ViewModels/TransferItemViewModel.cs`
- Modify: `src/PcBridge.Client/MainWindow.xaml`
- Modify: `src/PcBridge.Client/MainWindow.xaml.cs`
- Modify: `src/PcBridge.Client/Styles/Theme.xaml`
- Test: `tests/PcBridge.Client.Tests/MainViewModelP2pTests.cs`

**Interfaces:**
- Consumes: `P2pSessionCoordinator`, `P2pTransferCoordinator`, `LocalHistoryRepository`, `PayloadPreparer`, and existing `NotificationService`.
- Produces: the approved screens and commands without `BridgeApiClient`/server URL runtime dependency.

- [ ] **Step 1: Write failing ViewModel behavior tests**

Construct `MainViewModel` with fake session/transfer coordinators. Cover:

```csharp
[Fact]
public async Task Receive_only_disables_send_but_keeps_accept_and_reject()
{
    var vm = CreateViewModel(receiveOnly: true);
    await vm.UnlockAsync(TestPin);
    vm.SelectedIncoming = IncomingOffer();

    Assert.False(vm.SendSelectedCommand.CanExecute(null));
    Assert.True(vm.AcceptTransferCommand.CanExecute(null));
    Assert.True(vm.RejectTransferCommand.CanExecute(null));
}
```

Also cover pairing code display, incoming PC name/host/verification, approval saving profile, direct-connection error copy, local delete-all history, sounds on request/accept/complete, and offline recipient send rejection.

- [ ] **Step 2: Run ViewModel tests and verify RED**

Run: `dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release --filter FullyQualifiedName~MainViewModelP2pTests`

Expected: tests fail because current ViewModel requires server API behavior.

- [ ] **Step 3: Inject P2P services and migrate profile setup/unlock**

Change first profile creation to `CreateProfileAsync(deviceName, pin, pinConfirm)` and omit a server URL. On unlock:

1. Decrypt the vault.
2. Run `PortableProfileMigrator.EnsureP2pIdentity`.
3. Before saving a changed profile, copy `secure.dat` to `secure.dat.pre-p2p.bak` only if that backup does not exist.
4. Save the migrated profile using the active PIN.
5. Start the hidden P2P session after `MainWindow` supplies the HWND.

Keep the active PIN only in memory while unlocked, as a `char[]`/string scoped to the ViewModel, and clear the reference on lock/dispose.

- [ ] **Step 4: Replace server collections/actions with P2P state**

Map trusted profiles to device cards; session events update online/direct-failed states. Pairing commands call the coordinator. Transfer commands call the direct coordinator. History reads/writes local JSON. Delete-all confirmation text becomes `이 포터블 장치의 전송 기록을 모두 삭제할까요? 다운로드된 실제 파일은 삭제되지 않습니다.`

- [ ] **Step 5: Update XAML hierarchy and accessible states**

Remove first-run and settings `중계 서버 주소` fields. Replace the header server text with `P2P: 연결됨/연결 중/오류`. In advanced settings show signal service URL and explanatory text `연결 정보만 교환하며 파일은 저장하지 않습니다.`

Device cards show text plus icon for `온라인`, `오프라인`, `직접 연결 불가`. Active transfers show a `P2P 직접` badge. Keep minimum 40×40 hit areas, visible focus, existing semantic labels, destructive confirmations, and no color-only state.

- [ ] **Step 6: Initialize hidden transport from the real window handle**

In `MainWindow.SourceInitialized`, obtain `new WindowInteropHelper(this).Handle`, create `WebView2P2pTransport` with `PortablePaths`, pass it to the ViewModel/session coordinator, and surface a specific WebView2 runtime error without launching an installer or terminal.

- [ ] **Step 7: Run ViewModel tests and build**

Run:

```powershell
dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release --filter FullyQualifiedName~MainViewModelP2pTests
dotnet build PcBridge.slnx -c Release --no-restore
git diff --check
```

Expected: ViewModel tests pass; build has zero errors and zero warnings.

- [ ] **Step 8: Render and inspect the actual UI**

Launch a clean portable test copy, create a test profile, and inspect the real WPF UI at 1166×753 and the minimum supported resized width. Verify keyboard traversal, visible focus, P2P state copy, pairing request details, receive-only state, transfer progress layout, history confirmation, and no terminal window. Capture console/crash logs and fix any runtime exception before continuing.

---

### Task 8: End-to-end pairing and direct file transfer on two portable identities

**Files:**
- Create: `tests/PcBridge.Client.Tests/P2pEndToEndTests.cs`
- Create: `scripts/test-p2p-two-instance.ps1`
- Create runtime data only: `.e2e/p2p-left/`, `.e2e/p2p-right/`

**Interfaces:**
- Consumes: complete P2P client from Tasks 1-7.
- Produces: repeatable evidence for two identities, direct candidate type, approval gate, bytes, hash, history, and cleanup.

- [ ] **Step 1: Write an integration test for two real transports**

The test creates two identities and coordinators, uses unique PeerJS IDs, performs code/join/verification/approval, offers a deterministic 8 MiB file, confirms zero chunks before acceptance, accepts, completes, and asserts:

```csharp
Assert.Equal(leftVerification, rightVerification);
Assert.All(connections, c => Assert.DoesNotContain("relay", new[] { c.LocalCandidateType, c.RemoteCandidateType }));
Assert.Equal(expectedHash, await Sha256Async(receivedPath));
Assert.Single(await leftHistory.LoadAsync());
Assert.Single(await rightHistory.LoadAsync());
```

- [ ] **Step 2: Run the integration test and diagnose before changing production code**

Run: `dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release --filter FullyQualifiedName~P2pEndToEndTests`

Expected: PASS with PeerServer Cloud reachable and a non-relay selected candidate pair. If it fails, capture PeerJS error, ICE connection state, candidate types, WebView2 version, and exact boundary where the message stopped.

- [ ] **Step 3: Add a two-process GUI verification script**

The PowerShell script accepts two already-published client directories, verifies both are workspace children, starts exactly one `PCBridge.exe` from each directory without shell command composition, and prints only PIDs/paths. It must not type PINs or automate UI. UI interaction remains through Computer Use.

- [ ] **Step 4: Verify real GUI pairing and acceptance**

Using Computer Use, operate the two exact test windows:

1. Create/unlock profiles `P2P 테스트 A` and `P2P 테스트 B` with test-only PINs.
2. Create a code on A and enter it on B.
3. Confirm the same four-digit verification number and B PC name on A.
4. Approve on A.
5. Select an 8 MiB deterministic test file on A.
6. Confirm B shows a request and A has sent zero bytes.
7. Accept on B and observe progress/ETA on both.
8. Confirm SHA-256 and final file under B's `다운로드`.
9. Close both and verify no `PCBridge.Relay.exe`, visible console, WebView controller process owned after app exit, or port 5084 listener remains.

- [ ] **Step 5: Run targeted regression and diff check**

Run:

```powershell
dotnet test tests/PcBridge.Core.Tests/PcBridge.Core.Tests.csproj -c Release
dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release --filter "Category!=Internet"
git diff --check
```

Expected: all Core/offline Client tests pass.

---

### Task 9: Remove shipped relay path and update portable publishing

**Files:**
- Delete: `src/PcBridge.Client/Services/BridgeApiClient.cs`
- Delete: `src/PcBridge.Client/Services/LocalRelayManager.cs`
- Delete: `src/PcBridge.Core/Portable/LocalRelayLaunchPolicy.cs`
- Delete: `tests/PcBridge.Core.Tests/LocalRelayLaunchPolicyTests.cs`
- Modify or delete after references are gone: `src/PcBridge.Client/Services/TransferEngine.cs`
- Modify: `scripts/publish-portable.ps1`
- Modify: `README.md`
- Modify: `PcBridge.slnx`

**Interfaces:**
- Consumes: all direct P2P production paths and tests.
- Produces: a client artifact with `PCBridge.exe`, P2P assets, instructions, no relay executable, and preserved user state on in-place update.

- [ ] **Step 1: Prove legacy client code has no remaining callers**

Run:

```powershell
rg -n "BridgeApiClient|LocalRelayManager|LocalRelayLaunchPolicy|PCBridge\.Relay|localhost:5084" src/PcBridge.Client src/PcBridge.Core tests/PcBridge.Client.Tests
```

Expected: results only in files scheduled for deletion or explicit migration/error documentation. Do not delete until this check is satisfied.

- [ ] **Step 2: Delete obsolete client relay files with apply_patch**

Remove only the four exact files listed above. If `TransferEngine.cs` contains no behavior after `PayloadPreparer` extraction, delete it; otherwise reduce it to behavior still used by P2P and rename it before deletion. Keep `src/PcBridge.Server` source available as legacy reference but remove it from the default solution/publish path so it cannot be mistaken for the current product.

- [ ] **Step 3: Write a failing publish-artifact verification**

Add to `scripts/publish-portable.ps1` postconditions that throw unless:

```powershell
Test-Path (Join-Path $clientOutput 'PCBridge.exe')
Test-Path (Join-Path $clientOutput 'P2pAssets\engine.html')
Test-Path (Join-Path $clientOutput 'P2pAssets\peerjs.min.js')
```

and throw if `PCBridge.Relay.exe` exists. Run publishing to a staging output and observe the old script fail the new postcondition before removing server publication.

- [ ] **Step 4: Simplify publishing to one portable client**

Publish only `PcBridge.Client.csproj` self-contained win-x64. Copy `README.md` as `사용설명서.md`; do not publish/copy `PcBridge.Server.exe`. Keep destructive cleanup limited to the explicitly supplied staging directory under the workspace. Standard artifact updates copy executable/assets/readme over existing files without deleting `.pcbridge` or `다운로드`.

- [ ] **Step 5: Rewrite README for direct-only behavior**

Document PeerServer as signaling only, both apps must be open, no TURN/fallback, accept/reject before bytes, receive-only, progress/ETA, local history/delete-all, WebView2 requirement, direct-connect failure guidance, portable folders, and migration. Remove all instructions that tell normal users to start localhost relay or configure a file relay server.

- [ ] **Step 6: Run full tests, build, publish staging, and inspect contents**

Run:

```powershell
dotnet test PcBridge.slnx -c Release --no-restore
dotnet build PcBridge.slnx -c Release --no-restore
powershell -ExecutionPolicy Bypass -File scripts/publish-portable.ps1 -OutputRoot artifacts/.staging-p2p
Get-ChildItem -Recurse -Force artifacts/.staging-p2p/PCBridge-Portable | Select-Object FullName,Length
git diff --check
```

Expected: tests/build succeed with zero warnings/errors; staging contains client, P2P assets, instructions, and no relay executable.

---

### Task 10: Final portable migration, runtime verification, and handoff

**Files:**
- Update artifact without deleting user state: `artifacts/PCBridge-Portable/PCBridge.exe`
- Add artifact assets: `artifacts/PCBridge-Portable/P2pAssets/engine.html`
- Add artifact assets: `artifacts/PCBridge-Portable/P2pAssets/peerjs.min.js`
- Add artifact license: `artifacts/PCBridge-Portable/P2pAssets/PEERJS-LICENSE.txt`
- Update artifact docs: `artifacts/PCBridge-Portable/사용설명서.md`

**Interfaces:**
- Consumes: verified staging artifact from Task 9.
- Produces: user-ready P2P portable folder while retaining existing encrypted profile/downloads.

- [ ] **Step 1: Record current standard artifact state**

Before copying, record existence and hashes/sizes without reading secrets:

```powershell
Test-Path artifacts/PCBridge-Portable/.pcbridge/secure.dat
Test-Path artifacts/PCBridge-Portable/다운로드
Get-FileHash artifacts/.staging-p2p/PCBridge-Portable/PCBridge.exe -Algorithm SHA256
```

- [ ] **Step 2: Stop only the exact standard artifact process**

Resolve `ExecutablePath` through `Win32_Process`, select only `PCBridge.exe` whose full path equals the standard artifact path, and stop that PID. Do not stop other builds or recursively remove the artifact directory.

- [ ] **Step 3: Copy staged product files without deleting portable state**

Copy `PCBridge.exe`, `P2pAssets/`, and `사용설명서.md` with overwrite. Remove an obsolete standard `PCBridge.Relay.exe` only after resolving its exact path inside `artifacts/PCBridge-Portable`; preserve `.pcbridge`, `다운로드`, and any user files.

- [ ] **Step 4: Launch the standard artifact and verify migration UI**

Do not request or automate the user's actual PIN. Verify the unlock window starts without terminal and shows P2P product copy. Use a clean staging copy with a test-only PIN to verify actual profile migration, stable peer registration, pairing, direct transfer, history delete-all, receive-only, and app shutdown.

- [ ] **Step 5: Verify no file-relay behavior remains**

While the two test clients transfer, inspect process paths, listening TCP ports, WebRTC candidate types, and network logs. Expected:

- no `PCBridge.Relay.exe` process;
- no `127.0.0.1:5084` listener;
- PeerServer traffic contains signaling only;
- selected candidate types are not `relay`;
- received SHA-256 equals source;
- app exit closes WebView2 child processes owned by the app.

- [ ] **Step 6: Run final fresh verification**

Run:

```powershell
dotnet test PcBridge.slnx -c Release --no-restore
dotnet build PcBridge.slnx -c Release --no-restore
git diff --check
```

Then compare SHA-256 for staged and standard `PCBridge.exe`/P2P assets, confirm existing `secure.dat` and `다운로드` still exist, and record exact test counts plus build warning/error counts.

- [ ] **Step 7: Report verified scope and remaining network limitation**

Report the executable link, changed architecture, test/build/runtime evidence, preserved state, and the direct-only limitation: networks that block a STUN/ICE direct candidate pair will show `직접 연결 불가` and will not relay the file.
