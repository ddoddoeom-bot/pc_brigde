# PC Bridge Security Hardening Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 기존 사용자 데이터를 보존하면서 PC Bridge의 P2P 실행 자산, WebView2, 전송 프로토콜, Vault 및 배포물 무결성을 강화한다.

**Architecture:** 신뢰 경계별로 작은 정책 클래스를 만들고 기존 coordinator와 build script가 이를 소비하게 한다. 데이터 마이그레이션은 v1 읽기와 v2 쓰기를 분리하고 원자적 교체 및 단일 백업으로 실패 복구를 보장한다.

**Tech Stack:** .NET 8, WPF, WebView2, xUnit, PowerShell, WiX Toolset 4, Windows DPAPI, Authenticode

**Spec:** `docs/superpowers/specs/2026-08-28-pc-bridge-security-hardening-design.md`

## Global Constraints

- 실제 다운로드 파일은 암호화하지 않는다.
- 직접 P2P와 숫자 8자리 PIN UX를 유지한다.
- 기존 장치 신원, 연결 공간, 신뢰 관계, 테마, 기록과 다운로드 파일을 보존한다.
- 외부 릴레이나 신규 서버 의존성을 추가하지 않는다.
- 모든 동작 변경은 실패하는 회귀 테스트를 먼저 확인한다.

---

### Task 1: Embedded P2P engine and origin policy

**Files:**
- Create: `src/PcBridge.Client/P2p/P2pEngineAssetProvider.cs`
- Modify: `src/PcBridge.Client/PcBridge.Client.csproj`
- Modify: `src/PcBridge.Client/P2p/P2pTransportModels.cs`
- Modify: `src/PcBridge.Client/P2p/WebView2P2pTransport.cs`
- Modify: `scripts/publish-portable.ps1`
- Modify: `scripts/publish-installer.ps1`
- Modify: `installer/PcBridge.Installer/Package.wxs`
- Test: `tests/PcBridge.Client.Tests/P2pEngineSecurityTests.cs`

**Interfaces:**
- Produces: `P2pEngineAssetProvider.PrepareAsync(string userDataDirectory, CancellationToken) : Task<P2pEngineAssets>`
- Produces: `P2pEngineOriginPolicy.IsAllowed(Uri expectedEngineUri, string? source) : bool`
- Produces: `P2pEngineAssets.EngineHtmlPath : string`

- [ ] **Step 1: Write failing tests** proving embedded resources are present, prepared bytes equal the repository fixtures, tampered extracted files are repaired, and a different WebMessage source is rejected.
- [ ] **Step 2: Run** `dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release --filter "FullyQualifiedName~P2pEngineSecurityTests"` and confirm the new tests fail because the provider and policy do not exist.
- [ ] **Step 3: Implement** `P2pEngineAssetProvider` with SHA-256 verification, `.new` writes and atomic moves; change the project assets to `EmbeddedResource`; load the prepared engine path before WebView creation.
- [ ] **Step 4: Harden** WebView settings with `AreHostObjectsAllowed = false`, cancel `FrameNavigationStarting`, check `args.Source`, and reject WebMessage JSON over the protocol limit.
- [ ] **Step 5: Remove** external engine requirements from portable/MSI scripts and WiX while retaining `PEERJS-LICENSE.txt`.
- [ ] **Step 6: Run** the focused test command and the complete Client test project; both must pass.
- [ ] **Step 7: Commit** with `security: embed and verify p2p engine assets`.

### Task 2: Protocol input limits and safe received filenames

**Files:**
- Create: `src/PcBridge.Core/P2p/P2pProtocolLimits.cs`
- Modify: `src/PcBridge.Core/Transfer/TransferFilePolicy.cs`
- Modify: `src/PcBridge.Client/P2p/WebView2P2pTransport.cs`
- Modify: `src/PcBridge.Client/P2p/P2pTransferCoordinator.cs`
- Test: `tests/PcBridge.Core.Tests/P2pTransferProtocolTests.cs`
- Test: `tests/PcBridge.Core.Tests/TransferLifecycleTests.cs`
- Test: `tests/PcBridge.Client.Tests/P2pTransferCoordinatorTests.cs`

**Interfaces:**
- Produces: `P2pProtocolLimits.ValidateOffer(TransferOffer offer) : void`
- Produces: `P2pProtocolLimits.ValidateControlMessage(string kind, string payloadJson) : void`
- Produces: `TransferFilePolicy.ValidateReceivedFileName(string requestedFileName) : string`

- [ ] **Step 1: Write failing table-driven tests** for path segments, `CON`/`NUL`, NTFS ADS colons, control characters, names over 240 characters, more than 100,000 manifest entries, cancellation reasons over 1,024 characters and JSON over 1 MiB.
- [ ] **Step 2: Run** the focused Core and Client tests and confirm each new boundary test fails for the missing validation.
- [ ] **Step 3: Implement** literal protocol limits and normalize only a single valid Windows file name; call the validators before allocating transfer state or destination files.
- [ ] **Step 4: Run** focused tests and all Core/Client tests.
- [ ] **Step 5: Commit** with `security: bound transfer protocol inputs`.

### Task 3: Bind transfer controls to authenticated peer connections

**Files:**
- Modify: `src/PcBridge.Client/P2p/P2pTransferCoordinator.cs`
- Test: `tests/PcBridge.Client.Tests/P2pTransferCoordinatorTests.cs`
- Test: `tests/PcBridge.Client.Tests/P2pEndToEndTests.cs`

**Interfaces:**
- Produces: private validation equivalent to `MatchesOutgoing(OutgoingTransfer transfer, TrustedControlMessageEventArgs args) : bool`
- Consumes: existing `TrustedControlMessageEventArgs.ConnectionId` and `.Peer.DeviceId`

- [ ] **Step 1: Write failing tests** where a second trusted peer reuses a known transfer ID for decision, resume, ack, completed and cancelled messages; assert the legitimate transfer state is unchanged.
- [ ] **Step 2: Run** focused coordinator tests and confirm the forged-control cases fail.
- [ ] **Step 3: Pass** the trusted event context into each receive handler and require both peer device ID and connection ID to match the stored transfer.
- [ ] **Step 4: Add** the same binding to incoming cancellation and chunk delivery.
- [ ] **Step 5: Run** focused tests, P2P end-to-end tests and all Client tests.
- [ ] **Step 6: Commit** with `security: bind transfer controls to authenticated peers`.

### Task 4: DPAPI-backed Vault v2 migration

**Files:**
- Create: `src/PcBridge.Core/Security/IVaultPepperProvider.cs`
- Create: `src/PcBridge.Client/Services/WindowsVaultPepperProvider.cs`
- Modify: `src/PcBridge.Core/Security/PortableVault.cs`
- Modify: `src/PcBridge.Client/ViewModels/MainViewModel.cs`
- Modify: `tests/PcBridge.Core.Tests/PortableVaultTests.cs`
- Create: `tests/PcBridge.Client.Tests/WindowsVaultPepperProviderTests.cs`
- Modify: `tests/PcBridge.Client.Tests/MainViewModelP2pTests.cs`

**Interfaces:**
- Produces: `IVaultPepperProvider.GetOrCreateAsync(string vaultPath, CancellationToken) : Task<byte[]>`
- Produces: `PortableVault.UnlockWithMigrationAsync(string path, string pin, IVaultPepperProvider provider, CancellationToken) : Task<VaultUnlockResult>`
- Produces: `VaultUnlockResult(Profile, Migrated)`

- [ ] **Step 1: Write failing Core tests** for v2 round-trip, wrong/missing pepper failure, v1 read followed by v2 atomic migration, one-time `.pre-v2.bak`, and unchanged `PortableProfile` values.
- [ ] **Step 2: Run** focused Vault tests and confirm failure because v2 APIs do not exist.
- [ ] **Step 3: Implement** v2 HKDF composition from the PIN-derived key and 32-byte pepper, authenticated version metadata, zeroing of all key material, and v1 compatibility.
- [ ] **Step 4: Write failing Windows tests** for DPAPI-protected pepper creation, stable reload and corrupt sidecar rejection.
- [ ] **Step 5: Implement** `WindowsVaultPepperProvider` with `DataProtectionScope.CurrentUser`, atomic `.new` writes and restrictive file attributes where supported.
- [ ] **Step 6: Integrate** profile creation, unlock, legacy claim and persistence queue with the same provider instance; migrate only after successful v1 decryption.
- [ ] **Step 7: Run** Vault, MainViewModel and full Core/Client tests.
- [ ] **Step 8: Commit** with `security: migrate vaults to host-protected v2`.

### Task 5: Dependency and lifecycle cleanup

**Files:**
- Modify: `tests/PcBridge.Core.Tests/PcBridge.Core.Tests.csproj`
- Modify: `tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj`
- Modify: `tests/PcBridge.Server.Tests/PcBridge.Server.Tests.csproj`
- Modify: `src/PcBridge.Client/ViewModels/MainViewModel.cs`
- Test: existing lifecycle and shutdown tests

**Interfaces:**
- Produces: no new public API; ensures owned `SemaphoreSlim` and P2P transports are disposed exactly once.

- [ ] **Step 1: Update** test SDK/xUnit/runner/coverage packages to versions whose transitive graph has no known high-severity advisory.
- [ ] **Step 2: Run** `dotnet restore PcBridge.slnx` and `dotnet list PcBridge.slnx package --vulnerable --include-transitive`; production and test projects must report no vulnerable packages.
- [ ] **Step 3: Write a failing lifecycle test** that performs repeated start/dispose and verifies no P2P transport or persistence operation remains active.
- [ ] **Step 4: Implement** narrowly scoped disposal changes without restructuring unrelated view-model code.
- [ ] **Step 5: Run** all tests and analyzer build; record remaining non-security warnings separately.
- [ ] **Step 6: Commit** with `refactor: tighten p2p resource ownership`.

### Task 6: Authenticode-capable release pipeline and v0.5

**Files:**
- Create: `scripts/sign-artifact.ps1`
- Modify: `scripts/publish-release.ps1`
- Modify: `scripts/publish-portable.ps1`
- Modify: `scripts/publish-installer.ps1`
- Modify: `Directory.Build.props`
- Modify: `tests/PcBridge.Client.Tests/ReleaseVersionScriptTests.cs`
- Create: `tests/PcBridge.Client.Tests/ReleaseSigningScriptTests.cs`
- Modify: `README.md`

**Interfaces:**
- Produces: script parameters `-CertificatePath`, `-CertificatePassword`, `-TimestampUrl`, `-SignToolPath`
- Produces: `sign-artifact.ps1 -Path <file> ...` that exits non-zero unless Authenticode status is `Valid`

- [ ] **Step 1: Write failing script tests** using a temporary self-signed test certificate to prove EXE/MSI signing, timestamp argument propagation, invalid certificate failure and unsigned-mode labeling.
- [ ] **Step 2: Run** focused release tests and confirm they fail because the signing script and parameters do not exist.
- [ ] **Step 3: Implement** signing after client publish and after MSI creation; never place passwords in files or command output.
- [ ] **Step 4: Set** `PcBridgeVersion` to `0.5.0` for this security release and keep future release increments centralized.
- [ ] **Step 5: Run** release script tests and build unsigned local artifacts; if a trusted certificate is unavailable, record only the external signing status as pending.
- [ ] **Step 6: Commit** with `build: add authenticated release signing`.

### Task 7: Completion audit and release artifacts

**Files:**
- Modify: `docs/EXCEPTION_QA_CHECKLIST.md`
- Modify: `docs/NEXT_BUILD_TODO.md`
- Modify: `docs/ROADMAP.md`
- Output: `artifacts/PCBridge-Portable.zip`
- Output: `artifacts/PCBridge-Setup.msi`

**Interfaces:**
- Consumes: all earlier tasks and the security design verification criteria.

- [ ] **Step 1: Run** `dotnet test PcBridge.slnx -c Release` and all Server tests; require zero failures.
- [ ] **Step 2: Run** Release analyzer build and confirm no new security warnings.
- [ ] **Step 3: Run** the two-instance P2P script for restart/reconnect, offer acceptance, control binding, cancellation, resume and multi-file transfer.
- [ ] **Step 4: Run** portable and installer publication, inspect ZIP/MSI contents, verify versions, icons, external P2P assets absence and user-data absence.
- [ ] **Step 5: Run** NuGet vulnerability audit and secret scan over tracked source files.
- [ ] **Step 6: Update** QA, roadmap and next-build documents with exact commands, counts, artifact hashes and the certificate status.
- [ ] **Step 7: Review** every requirement in the spec against direct evidence and run `git diff --check` plus `git status --short`.
- [ ] **Step 8: Commit** with `release: build pc bridge v0.5 security hardening`.
