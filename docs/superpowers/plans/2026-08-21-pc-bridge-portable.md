# PC Bridge Portable Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (- [ ]) syntax for tracking.

**Goal:** Build a tested Windows portable client and relay server that pair trusted portable identities and transfer accepted files with progress, resume, notifications, and scoped history.

**Architecture:** A .NET 8 WPF client stores a PIN-encrypted portable profile beside the executable and polls an ASP.NET Core relay API. A Core library owns security, domain state, persistence contracts, and transfer rules so both the server and tests exercise the same behavior. The server stores metadata in a locked JSON state file and in-flight payloads in a temporary directory.

**Tech Stack:** C# 12, .NET 8, WPF, ASP.NET Core Minimal APIs, System.Text.Json, built-in cryptography, xUnit.

**Spec:** docs/superpowers/specs/2026-08-21-pc-bridge-portable-design.md

## Global constraints

- Windows 10/11 x64 client; no installer, registry registration, or Windows service.
- File bytes never move before receiver acceptance.
- Downloaded files are plaintext; credentials and metadata in the portable profile are PIN-encrypted.
- No silent overwrite, silent auto-download, transitive forwarding, or remote deletion of downloaded files.
- Production server URL must support HTTPS; localhost HTTP is allowed for development.

---

### Task 1: Solution skeleton and portable security core

**Files:**
- Create: PcBridge.sln, Directory.Build.props
- Create: src/PcBridge.Core/PcBridge.Core.csproj
- Create: src/PcBridge.Core/Portable/PortablePaths.cs
- Create: src/PcBridge.Core/Security/PortableVault.cs
- Create: src/PcBridge.Core/Security/PortableProfile.cs
- Create: tests/PcBridge.Core.Tests/PcBridge.Core.Tests.csproj
- Create: tests/PcBridge.Core.Tests/PortablePathsTests.cs
- Create: tests/PcBridge.Core.Tests/PortableVaultTests.cs

**Interfaces:**
- PortablePaths.Create(string baseDirectory) returns normalized Download, Data, Temp, and Logs paths and creates writable directories.
- PortableVault.CreateAsync(path, pin, profile) and UnlockAsync(path, pin) persist and recover a PortableProfile.

- [ ] Write tests proving paths remain relative to a moved base folder, an eight-digit PIN is required, a correct PIN round-trips a profile, and a wrong PIN cannot decrypt it.
- [ ] Run dotnet test tests/PcBridge.Core.Tests and confirm failures name missing PortablePaths and PortableVault behavior.
- [ ] Implement PBKDF2-SHA256 plus AES-GCM vault format with random salt and nonce; never persist the PIN.
- [ ] Run the tests and confirm all Task 1 tests pass.

### Task 2: Domain rules for pairing, permissions, transfer lifecycle, and history

**Files:**
- Create: src/PcBridge.Core/Domain/Models.cs
- Create: src/PcBridge.Core/Domain/BridgeState.cs
- Create: src/PcBridge.Core/Domain/BridgeService.cs
- Create: tests/PcBridge.Core.Tests/PairingTests.cs
- Create: tests/PcBridge.Core.Tests/TransferLifecycleTests.cs
- Create: tests/PcBridge.Core.Tests/HistoryTests.cs

**Interfaces:**
- BridgeService.RegisterDevice, CreatePairing, JoinPairing, ApprovePairing, CreateTransfer, RespondToTransfer, MarkUploaded, CompleteDelivery, GetHistory, and DeleteHistory mutate BridgeState under a lock.
- Result<T> returns either a value or a stable error code suitable for API mapping.

- [ ] Write failing tests for code expiry, verification number stability, mutual trust after approval, receive-only rejection, no upload before acceptance, verified completion, participant-only history, and global metadata deletion.
- [ ] Run the focused tests and confirm they fail for missing domain behavior.
- [ ] Implement the smallest deterministic domain service that satisfies the transitions and validations.
- [ ] Run all Core tests and refactor duplicated fixtures while green.

### Task 3: Persistent relay API and resumable payload store

**Files:**
- Create: src/PcBridge.Server/PcBridge.Server.csproj
- Create: src/PcBridge.Server/Program.cs
- Create: src/PcBridge.Server/Storage/JsonBridgeRepository.cs
- Create: src/PcBridge.Server/Storage/PayloadStore.cs
- Create: tests/PcBridge.Server.Tests/PcBridge.Server.Tests.csproj
- Create: tests/PcBridge.Server.Tests/PayloadStoreTests.cs
- Create: tests/PcBridge.Server.Tests/ApiFlowTests.cs

**Interfaces:**
- PayloadStore.GetOffsetAsync, AppendAsync, OpenReadAsync, and DeleteAsync use transfer IDs as opaque names and reject mismatched offsets.
- REST endpoints expose device registration/heartbeat, pairing, device list, incoming/outgoing requests, response, upload offset/content, ranged download, completion, history, and history deletion.

- [ ] Write failing tests for offset mismatch, append/resume, API authentication, pair-approve-request-accept flow, and receive-only enforcement.
- [ ] Run Server tests and confirm expected failures.
- [ ] Implement JSON persistence with atomic replace and PayloadStore with per-transfer semaphores.
- [ ] Implement authenticated Minimal API endpoints mapping domain error codes to 400, 401, 403, 404, or 409.
- [ ] Run all server and core tests.

### Task 4: Client API, transfer engine, and notifications

**Files:**
- Create: src/PcBridge.Client/PcBridge.Client.csproj
- Create: src/PcBridge.Client/Services/BridgeApiClient.cs
- Create: src/PcBridge.Client/Services/TransferEngine.cs
- Create: src/PcBridge.Client/Services/NotificationService.cs
- Create: src/PcBridge.Client/ViewModels/TransferItemViewModel.cs
- Create: tests/PcBridge.Core.Tests/TransferMathTests.cs

**Interfaces:**
- BridgeApiClient wraps every relay endpoint and applies device headers.
- TransferEngine.UploadAsync and DownloadAsync report TransferProgress(BytesTransferred, TotalBytes, BytesPerSecond, Eta), persist .partial files, and resume from server/local offsets.
- TransferMath.Estimate uses a smoothed byte rate and returns null ETA before enough samples exist.

- [ ] Write failing tests for ETA calculation, rate smoothing, collision-safe download names, and FAT32 size validation.
- [ ] Run focused tests and confirm expected failures.
- [ ] Implement transfer math and path policies in Core.
- [ ] Implement streaming upload/download with cancellation, resume, SHA-256 verification, and atomic final move.
- [ ] Implement grouped SystemSounds and Windows toast fallback notifications without adding a runtime package.
- [ ] Run all tests.

### Task 5: Accessible WPF portable interface

**Files:**
- Create: src/PcBridge.Client/App.xaml and App.xaml.cs
- Create: src/PcBridge.Client/MainWindow.xaml and MainWindow.xaml.cs
- Create: src/PcBridge.Client/ViewModels/MainViewModel.cs
- Create: src/PcBridge.Client/ViewModels/ObservableObject.cs
- Create: src/PcBridge.Client/ViewModels/AsyncCommand.cs
- Create: src/PcBridge.Client/Styles/Theme.xaml

**Interfaces:**
- MainViewModel owns unlock/setup, polling, pairing, device selection, incoming decisions, active transfer progress, history deletion, receive-only setting, and explicit lock.
- MainWindow code-behind is limited to PasswordBox handoff, file/folder dialogs, drag/drop, and destructive confirmation dialogs.

- [ ] Build setup/unlock states with labelled password controls, visible errors, and keyboard focus.
- [ ] Build device dashboard, pairing panel, explicit recipient checkboxes, and drag/drop send surface.
- [ ] Build incoming request cards with Accept and Reject, file metadata, and destination path.
- [ ] Build progress rows with semantic text plus ProgressBar, speed, ETA, pause/resume/cancel, and empty/error states.
- [ ] Build participant-scoped history and global-delete confirmation that states downloaded files remain.
- [ ] Build settings for server URL, receive-only, sounds, portable identity, and reset.
- [ ] Run dotnet build and launch the server and client; inspect unlock, dashboard, pairing, request, progress, history, keyboard focus, and 1024x720/1440x900 layouts.

### Task 6: End-to-end verification and portable publishing

**Files:**
- Create: scripts/publish-portable.ps1
- Create: README.md
- Create: .gitignore

**Interfaces:**
- scripts/publish-portable.ps1 builds Server and publishes Client self-contained for win-x64 into artifacts/PCBridge-Portable while preserving no runtime state.

- [ ] Run dotnet test PcBridge.sln -c Release and require zero failures.
- [ ] Run dotnet build PcBridge.sln -c Release and require zero warnings/errors owned by the project.
- [ ] Start the server and two isolated client data directories, then complete pairing, request, acceptance, upload, download, hash verification, history display, and global history deletion.
- [ ] Inspect the rendered WPF UI and logs for visible defects or unhandled exceptions.
- [ ] Run the portable publish script, execute the published client, and verify it creates 다운로드 and .pcbridge relative to its executable.
- [ ] Document local server startup, remote HTTPS deployment requirements, portable copying, FAT32 limitations, PIN reset, and lost-device revocation.
