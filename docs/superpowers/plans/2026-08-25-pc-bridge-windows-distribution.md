# PC Bridge Windows Distribution Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking. Execute inline because this workspace does not authorize subagent delegation.

**Goal:** Produce a preserved portable build and a per-user WiX MSI whose installed app owns separate storage and minimizes to the system tray.

**Architecture:** Compile two publish variants from the same WPF project using an installed-only compilation symbol. Centralize runtime path selection in a distribution service, keep notification balloons separate from installed tray lifecycle, and feed a deterministic installed publish directory into a WiX SDK project.

**Tech Stack:** .NET 8, WPF, Windows Forms `NotifyIcon`, PowerShell, WiX Toolset SDK 5.0.2.

**Spec:** `docs/superpowers/specs/2026-08-25-pc-bridge-multi-select-installer-design.md`

## Global Constraints

- Installed and portable profiles must never share a vault automatically.
- Installed data must be writable without administrator rights.
- Portable publishing must preserve existing `.pcbridge` and `다운로드` directories.
- Uninstall must not delete profile data or downloaded user files.
- The MSI must not include any current profile, log, temporary file, or downloaded file.
- Do not commit because the user did not request repository history changes.

---

### Task 1: Add distribution-aware runtime paths

**Files:**
- Create: `src/PcBridge.Client/Distribution/DistributionMode.cs`
- Create: `src/PcBridge.Client/Distribution/RuntimePathProvider.cs`
- Modify: `src/PcBridge.Client/ViewModels/MainViewModel.cs`
- Modify: `src/PcBridge.Client/App.xaml.cs`
- Create: `tests/PcBridge.Client.Tests/RuntimePathProviderTests.cs`

**Interfaces:**
- Produces: `DistributionMode.Current`, `DistributionMode.IsInstalled`, `RuntimePathProvider.Create(string hostKey)`, `RuntimePathProvider.GetCrashLogDirectory(string hostKey)`.

- [ ] Add failing path tests with explicit portable roots, local-app-data roots, and user download roots.
- [ ] Implement compile-time installed mode selection without checking the executable folder name.
- [ ] Route `MainViewModel` and crash logging through `RuntimePathProvider`.
- [ ] Verify portable paths remain byte-for-byte compatible and installed paths use `%LOCALAPPDATA%\PCBridge` plus `Downloads\PCBridge`.

### Task 2: Add installed-only tray lifecycle

**Files:**
- Create: `src/PcBridge.Client/Services/TrayWindowController.cs`
- Modify: `src/PcBridge.Client/MainWindow.xaml.cs`
- Modify: `src/PcBridge.Client/Services/NotificationService.cs`
- Create: `tests/PcBridge.Client.Tests/TrayWindowControllerTests.cs`

**Interfaces:**
- Produces: installed-only minimize interception, `Restore()`, `ExitRequested` and deterministic disposal.

- [ ] Add state tests for portable minimize, installed hide-to-tray, restore, close-X exit, and tray-menu exit.
- [ ] Reuse Windows Forms `NotifyIcon` already enabled by the client project; do not add a runtime package.
- [ ] Give the tray icon `PC Bridge`, `PC Bridge 열기`, and `종료` accessible text and actions.
- [ ] Ensure closing disposes both notification and tray icons exactly once.
- [ ] Manually verify installed minimize removes the taskbar button and tray restore returns the fixed 1045×849 window.

### Task 3: Create deterministic dual publishing

**Files:**
- Modify: `src/PcBridge.Client/PcBridge.Client.csproj`
- Modify: `scripts/publish-portable.ps1`
- Create: `scripts/publish-installer.ps1`
- Create: `installer/PcBridge.Installer/PcBridge.Installer.wixproj`
- Create: `installer/PcBridge.Installer/Package.wxs`
- Modify: `PcBridge.slnx`

**Interfaces:**
- Produces: `artifacts/PCBridge-Portable/`, `artifacts/PCBridge-Portable.zip`, `artifacts/PCBridge-Installed/`, `artifacts/PCBridge-Setup.msi`.

- [ ] Add an `Installed` MSBuild property that defines `PCBRIDGE_INSTALLED` only for the installed publish.
- [ ] Publish the installed client to a staging directory with the same release/runtime/single-file settings as portable.
- [ ] Author a per-user x64 WiX package under `%LOCALAPPDATA%\Programs\PCBridge`, embed its cabinet, register Apps & Features, and create Start Menu/Desktop shortcuts.
- [ ] Build the WiX project with `dotnet build`, copy only the MSI to the public artifact name, and validate MSI metadata using Windows Installer APIs.
- [ ] Assert both payloads contain `PCBridge.exe` and P2P assets but no `.pcbridge`, `다운로드`, logs, temp files, relay, or server executable.

### Task 4: Documentation and release verification

**Files:**
- Modify: `README.md`
- Modify: `docs/ROADMAP.md`
- Modify: `docs/NEXT_BUILD_TODO.md`

- [ ] Document the first-run 8-digit PIN and independent device identity for each distribution.
- [ ] Document installed storage, downloads, tray behavior, uninstall preservation, and portable replacement safety.
- [ ] Run all solution tests and both publish scripts.
- [ ] Launch both builds and verify their runtime paths differ.
- [ ] Install MSI, launch, minimize/restore/exit, uninstall, and verify user data preservation.
- [ ] Record exact artifact paths, sizes, hashes, test counts, and any manual verification limitation.
