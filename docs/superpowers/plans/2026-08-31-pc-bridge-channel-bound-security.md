# PC Bridge Channel-Bound Security Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Bind trusted-PC and pairing authentication to the actual WebRTC DTLS channel, throttle pairing-code attempts, simplify security UI, and publish a verified v0.8 test release.

**Architecture:** `engine.html` extracts the two SHA-256 DTLS fingerprints and passes them through `P2pConnectionChangedEventArgs`. Core transcript helpers define deterministic channel-bound pairing and challenge/proof signatures, while `P2pSessionCoordinator` owns the per-connection nonce state machine. Existing vault/profile records stay unchanged.

**Tech Stack:** .NET 8, C# 12, WPF, WebView2, PeerJS/WebRTC DataChannel, xUnit, PowerShell/WiX

**Spec:** `docs/superpowers/specs/2026-08-31-pc-bridge-channel-bound-security-design.md`

## Global Constraints

- Preserve the existing vault, device identity, trusted peer, connection-space, settings, and history data.
- Protocol v3 must fail closed against v0.7 and require both endpoints to update.
- Do not add a cryptography or UI dependency.
- Do not add TURN or a fallback relay.
- Downloaded files remain unencrypted by explicit product requirement.
- Do not claim trusted Windows distribution without a real trusted code-signing certificate.

---

### Task 1: DTLS fingerprint transport contract

**Files:**
- Create: `src/PcBridge.Core/P2p/DtlsChannelBinding.cs`
- Modify: `src/PcBridge.Client/P2p/P2pTransportModels.cs`
- Modify: `src/PcBridge.Client/P2p/WebView2P2pTransport.cs`
- Modify: `src/PcBridge.Client/P2pAssets/engine.html`
- Modify: `tests/PcBridge.Client.Tests/FakeP2pTransport.cs`
- Test: `tests/PcBridge.Core.Tests/DtlsChannelBindingTests.cs`
- Test: `tests/PcBridge.Client.Tests/P2pTransportContractTests.cs`
- Test: `tests/PcBridge.Client.Tests/P2pEngineSecurityTests.cs`

**Interfaces:**
- Produces: `DtlsChannelBinding.NormalizeSha256(string)`, `DtlsChannelBinding.Create(local, remote)`, and `P2pConnectionChangedEventArgs.LocalDtlsFingerprint` / `RemoteDtlsFingerprint`.

- [x] Write tests proving malformed/missing fingerprints fail and canonical SHA-256 fingerprints pass.
- [x] Run the focused Core and Client tests and confirm failures are caused by the missing contract.
- [x] Implement SDP fingerprint extraction, transport propagation, and C# normalization.
- [x] Run the focused tests and confirm they pass.

### Task 2: Mutual channel-bound trusted authentication

**Files:**
- Modify: `src/PcBridge.Core/P2p/P2pProtocolMessages.cs`
- Create: `src/PcBridge.Core/P2p/P2pSessionAuthentication.cs`
- Modify: `src/PcBridge.Client/P2p/P2pSessionEvents.cs`
- Modify: `src/PcBridge.Client/P2p/P2pSessionCoordinator.cs`
- Test: `tests/PcBridge.Core.Tests/P2pSessionAuthenticationTests.cs`
- Test: `tests/PcBridge.Client.Tests/P2pSessionCoordinatorTests.cs`

**Interfaces:**
- Produces: `AuthenticatedChallenge`, `AuthenticatedProof`, `P2pSessionAuthentication.BuildProofTranscript(...)`, and challenge/proof message kinds.

- [x] Write tests for a valid proof and rejection of a changed challenge, device, connection ID, fingerprint, time, and replay on a new channel.
- [x] Run focused tests and confirm the old hello protocol cannot satisfy them.
- [x] Implement protocol v3 challenge/proof exchange and remove `AuthenticatedHello` handling.
- [x] Run focused tests and confirm only the valid channel-bound exchange reaches Online.

### Task 3: Channel-bound pairing and attempt throttling

**Files:**
- Modify: `src/PcBridge.Core/P2p/P2pProtocolMessages.cs`
- Modify: `src/PcBridge.Core/P2p/P2pPairing.cs`
- Create: `src/PcBridge.Client/P2p/PairingAttemptLimiter.cs`
- Modify: `src/PcBridge.Client/P2p/P2pSessionCoordinator.cs`
- Test: `tests/PcBridge.Core.Tests/P2pPairingTests.cs`
- Test: `tests/PcBridge.Client.Tests/PairingAttemptLimiterTests.cs`
- Test: `tests/PcBridge.Client.Tests/P2pSessionCoordinatorTests.cs`

**Interfaces:**
- Produces: channel-bound `PairingHello`, v3 pairing IDs, and `PairingAttemptLimiter.CheckAndRecord()` / `Reset()`.

- [x] Write tests proving a fingerprint mismatch invalidates pairing approval and a sixth code attempt is blocked inside ten minutes.
- [x] Run focused tests and confirm the current pairing path fails them.
- [x] Implement pairing binding, v3 namespaces, and the attempt limiter.
- [x] Run focused tests and confirm success, cooldown, and existing-profile reconnect behavior.

### Task 4: Security UX and settings scrolling

**Files:**
- Modify: `src/PcBridge.Client/MainWindow.xaml`
- Modify: `tests/PcBridge.Client.Tests/MainWindowLayoutTests.cs`

**Interfaces:**
- Produces: one outer settings scroller, hidden empty pairing sections, explicit 4-digit comparison copy, and compact security status copy.

- [x] Write XAML behavior-contract tests for the non-scrolling pairing list, empty-state visibility triggers, and exact approval/status labels.
- [x] Run the layout tests and confirm they fail against the old settings UI.
- [x] Implement the smallest XAML/template/copy changes without altering other tabs or the sidebar selection border.
- [x] Run layout tests, build the UI harness, render Settings, and inspect the screenshot and runtime logs.

### Task 5: Trusted-signature release gate and documentation

**Files:**
- Modify: `scripts/publish-release.ps1`
- Modify: `tests/PcBridge.Client.Tests/ReleaseVersionScriptTests.cs`
- Modify: `README.md`
- Modify: `docs/NEXT_BUILD_TODO.md`

**Interfaces:**
- Produces: `publish-release.ps1 -RequireTrustedSignature`, which rejects a release before version increment when no certificate is supplied.

- [x] Write a script test proving required signing fails before changing the version file or invoking publishers.
- [x] Run the focused signing/version tests and confirm the missing gate causes failure.
- [x] Implement the fail-closed parameter and document trusted-certificate versus unsigned-test builds.
- [x] Run signing/version tests and confirm the existing self-signed test remains test-only.

### Task 6: Regression, release, and repository handoff

**Files:**
- Modify: `Directory.Build.props` through `scripts/publish-release.ps1`
- Modify: `README.md`
- Modify: `docs/ROADMAP.md`
- Modify: `docs/NEXT_BUILD_TODO.md`

**Interfaces:**
- Produces: v0.8 portable ZIP and MSI plus hashes, signature status, committed source, and pushed `main`.

- [x] Run all Core, Client, and Server tests plus vulnerable-package audit.
- [x] Run Release build and the real PeerJS two-instance/internet tests when the environment permits.
- [x] Inspect the Settings UI through the UI harness and verify no XAML/runtime errors.
- [x] Check the CurrentUser certificate store for a trusted code-signing certificate without exposing private material.
- [x] Run `publish-release.ps1` once to increment 0.7 to 0.8 and create both artifacts; sign only with a valid trusted certificate.
- [x] Record SHA-256 and Authenticode status, inspect the archive/MSI contents, commit, and push.
