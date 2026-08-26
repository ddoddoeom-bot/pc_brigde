# PC Bridge Stabilization and UX Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking. Multi-agent execution is disabled for this workspace, so execute inline with review checkpoints.

**Goal:** Ship one verified portable build that removes the accepted-transfer UI crash and repeated fatal dialogs, simplifies automatic P2P recipient selection, adds the approved 10-color theme picker, and transfers files between A and B using the same build.

**Architecture:** Fix the two runtime failure paths before touching UX. Keep the existing direct-only WebRTC transport and transfer coordinators, replace only the recipient selection presentation and appearance resources, persist the theme in the current host profile, then gate publishing on automated tests and a real two-PC transfer matrix.

**Tech Stack:** .NET 8, WPF, Microsoft.Web.WebView2 1.0.4129.50, PeerJS 1.5.5, WebRTC RTCDataChannel, xUnit 2.5.3, PowerShell portable publisher.

**Spec:** `docs/superpowers/specs/2026-08-24-pc-bridge-stabilization-ux-design.md`

## Global Constraints

- P0 crash fixes are completed and verified before recipient UX or theme work starts.
- Actual file bytes use only a verified non-`relay` WebRTC path; no TURN, cloud upload, file relay, or fallback is added.
- Receiver approval remains mandatory; automatic download is forbidden.
- Completed downloads remain plaintext under `다운로드/`.
- Preserve existing `.pcbridge`, `다운로드`, PIN, device identity, trust, spaces, and history during publishing.
- Do not add production dependencies, commit, create branches, or delete user data.
- Use `apply_patch` for authored file changes and run `git diff --check` after every task.
- Do not mark QA passed from XML parsing, compilation, or unit tests alone; render the actual WPF transfer cards and perform a two-PC acceptance test.

---

### Task 1: Lock the progress-binding crash behind a failing regression test

**Files:**
- Modify: `tests/PcBridge.Client.Tests/MainWindowLayoutTests.cs`
- Modify: `src/PcBridge.Client/MainWindow.xaml:464`
- Modify: `src/PcBridge.Client/MainWindow.xaml:591`

**Interfaces:**
- Consumes: `TransferItemViewModel.Percent` as a read-only UI value.
- Produces: two explicit one-way `ProgressBar.Value` bindings and a source-level regression guard.

- [ ] **Step 1: Add a failing binding-direction test**

Add this test to `MainWindowLayoutTests`:

```csharp
[Fact]
public void Transfer_progress_bars_bind_read_only_percent_one_way()
{
    var document = XDocument.Load(FindSourceFile());
    XNamespace presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    var values = document
        .Descendants(presentation + "ProgressBar")
        .Select(element => element.Attribute("Value")?.Value)
        .Where(value => value?.Contains("Percent", StringComparison.Ordinal) == true)
        .Cast<string>()
        .ToArray();

    Assert.Equal(2, values.Length);
    Assert.All(values, value => Assert.Contains("Mode=OneWay", value, StringComparison.Ordinal));
}
```

- [ ] **Step 2: Run the targeted test and verify RED**

Run:

```powershell
dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release --filter FullyQualifiedName~Transfer_progress_bars_bind_read_only_percent_one_way
```

Expected: FAIL because both bindings are currently `Value="{Binding Percent}"`.

- [ ] **Step 3: Make both bindings explicitly one-way**

Use this exact binding at both locations:

```xml
Value="{Binding Percent, Mode=OneWay}"
```

Do not make the ViewModel setter public and do not change transfer progress ownership.

- [ ] **Step 4: Run the targeted layout tests and diff check**

Run:

```powershell
dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release --filter FullyQualifiedName~MainWindowLayoutTests
git diff --check
```

Expected: all layout tests pass and diff check is clean.

---

### Task 2: Prevent recursive fatal-error dialogs

**Files:**
- Create: `src/PcBridge.Client/Services/FatalErrorGate.cs`
- Modify: `src/PcBridge.Client/App.xaml.cs`
- Create: `tests/PcBridge.Client.Tests/FatalErrorGateTests.cs`

**Interfaces:**
- Produces: `FatalErrorGate.TryEnter(): bool`, returning `true` once per process and `false` for all later calls.
- Consumes: existing crash log path and WPF `DispatcherUnhandledException` event.

- [ ] **Step 1: Write failing single-entry and concurrency tests**

```csharp
public sealed class FatalErrorGateTests
{
    [Fact]
    public void TryEnter_succeeds_only_once()
    {
        var gate = new FatalErrorGate();
        Assert.True(gate.TryEnter());
        Assert.False(gate.TryEnter());
    }

    [Fact]
    public void Concurrent_calls_have_exactly_one_winner()
    {
        var gate = new FatalErrorGate();
        var winners = Enumerable.Range(0, 64).AsParallel().Count(_ => gate.TryEnter());
        Assert.Equal(1, winners);
    }
}
```

- [ ] **Step 2: Run the tests and verify RED**

Run:

```powershell
dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release --filter FullyQualifiedName~FatalErrorGateTests
```

Expected: compile failure because `FatalErrorGate` does not exist.

- [ ] **Step 3: Implement the process-local gate**

```csharp
namespace PcBridge.Client.Services;

public sealed class FatalErrorGate
{
    private int _entered;
    public bool TryEnter() => Interlocked.Exchange(ref _entered, 1) == 0;
}
```

- [ ] **Step 4: Guard the WPF exception handler before opening a dialog**

In `App`, keep one gate instance. In `OnDispatcherUnhandledException`, set `eventArgs.Handled = true` first, return immediately for later entries, then write one log, show one message, and call `Shutdown(-1)` in `finally`:

```csharp
eventArgs.Handled = true;
if (!_fatalErrorGate.TryEnter()) return;

WriteCrashLog(eventArgs.Exception);
try
{
    MessageBox.Show(
        "PC Bridge에서 복구할 수 없는 오류가 발생했습니다. .pcbridge/logs 폴더에 진단 기록을 남겼습니다.",
        "PC Bridge 오류",
        MessageBoxButton.OK,
        MessageBoxImage.Error);
}
finally
{
    Shutdown(-1);
}
```

Route `AppDomain.CurrentDomain.UnhandledException` through the same gate before writing a log. Do not log or display the same dispatcher failure again while the first modal dialog owns a nested message loop.

- [ ] **Step 5: Run fatal-error tests, full Client tests, and diff check**

Run:

```powershell
dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release --filter FullyQualifiedName~FatalErrorGateTests
dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release
git diff --check
```

Expected: all tests pass.

---

### Task 3: Replace the misleading P2P checkbox with recipient-card selection

**Files:**
- Modify: `src/PcBridge.Client/ViewModels/DeviceSelectionViewModel.cs`
- Modify: `src/PcBridge.Client/ViewModels/MainViewModel.cs`
- Modify: `src/PcBridge.Client/MainWindow.xaml:299-345`
- Modify: `tests/PcBridge.Client.Tests/MainViewModelP2pTests.cs`
- Modify: `tests/PcBridge.Client.Tests/MainWindowLayoutTests.cs`

**Interfaces:**
- Consumes: `Devices`, `DeviceSelectionViewModel.IsSelected`, `CanSelect`, `Relations`, and authenticated presence events.
- Produces: private `MainViewModel.ReconcileDestinationSelection()`, tracked automatic-selection origin, and whole-card `ToggleButton` selection with no visible P2P checkbox.

- [ ] **Step 1: Add failing automatic-selection tests**

Add tests covering exactly one and multiple online peers:

```csharp
[Fact]
public void One_selectable_device_is_selected_automatically()
{
    using var vm = CreateViewModel();
    var only = new DeviceSelectionViewModel(Peer());
    only.ApplyPresence(PeerPresenceState.Online, null);
    vm.Devices.Add(only);

    Assert.True(only.IsSelected);
    Assert.Equal(1, vm.SelectedDestinationCount);
}

[Fact]
public void Multiple_selectable_devices_are_not_chosen_without_user_intent()
{
    using var vm = CreateViewModel();
    var academy = new DeviceSelectionViewModel(Peer());
    var wife = new DeviceSelectionViewModel(Peer() with
    {
        DeviceId = Guid.NewGuid(),
        DisplayName = "와이프 PC",
        HostName = "WIFE-PC"
    });
    academy.ApplyPresence(PeerPresenceState.Online, null);
    wife.ApplyPresence(PeerPresenceState.Online, null);
    vm.Devices.Add(academy);
    vm.Devices.Add(wife);

    Assert.Empty(vm.Devices.Where(device => device.IsSelected));
}
```

The assertions use the existing public `Devices` collection and presence API; do not expose the reconciliation method only for tests.

- [ ] **Step 2: Run the targeted tests and verify RED**

Run:

```powershell
dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release --filter "FullyQualifiedName~One_selectable_device|FullyQualifiedName~Multiple_selectable_devices"
```

Expected: compile failure because the reconciliation method does not exist.

- [ ] **Step 3: Implement deterministic selection reconciliation**

Track `_automaticallySelectedDeviceId` separately from explicit user choices and guard programmatic selection changes with `_reconcilingDestinationSelection`. Implement this behavior:

```csharp
private void ReconcileDestinationSelection()
{
    var selectable = Devices.Where(device => device.CanSelect).ToArray();
    _reconcilingDestinationSelection = true;
    try
    {
        if (_automaticallySelectedDeviceId is Guid automaticId && selectable.Length != 1)
        {
            var automatic = Devices.FirstOrDefault(device => device.Id == automaticId);
            if (automatic is not null) automatic.IsSelected = false;
            _automaticallySelectedDeviceId = null;
        }

        if (Devices.Any(device => device.IsSelected && device.CanSelect)) return;
        if (selectable.Length != 1) return;

        _automaticallySelectedDeviceId = selectable[0].Id;
        selectable[0].IsSelected = true;
    }
    finally
    {
        _reconcilingDestinationSelection = false;
    }
}
```

When an `IsSelected` change arrives outside the reconciliation guard, clear `_automaticallySelectedDeviceId` because it is explicit user intent. When the guard is active, update summary properties but skip recursive reconciliation. Call reconciliation after the full trusted-device list is applied and after presence or `CanSelect` changes. Preserve explicit multi-selection and let `DeviceSelectionViewModel` clear itself when it goes offline.

- [ ] **Step 4: Simplify presence copy**

Set these exact user-facing values:

```csharp
PeerPresenceState.Online => "전송 가능",
PeerPresenceState.Connecting => "연결 확인 중",
PeerPresenceState.DirectConnectionFailed => "직접 연결 불가",
_ => "오프라인"
```

Update `Offline_device_cannot_be_selected_until_direct_session_is_online` to assert `PresenceText == "전송 가능"`. Keep the existing green/gray/red visual status indicator and error tooltip.

- [ ] **Step 5: Convert each PC card to a native toggle control**

Replace the small `CheckBox` with a `ToggleButton` whose `IsChecked` is two-way bound to `IsSelected`, `IsEnabled` is bound to `CanSelect`, and template makes the whole card clickable. Include a visible check glyph and `AutomationProperties.Name` containing the PC display name and `받을 PC 선택`.

Hide the relation `ComboBox` when `Relations.Count` is 0 or 1; show it only for two or more relations. Do not remove the existing `SelectedRelation` data or multi-PC send behavior.

- [ ] **Step 6: Add a source regression test for the removed checkbox**

Assert that the quick-send device template contains `ToggleButton`, does not contain the old `CheckBox IsChecked="{Binding IsSelected}"`, and still binds `IsSelected` and `CanSelect`.

- [ ] **Step 7: Run recipient tests and diff check**

Run:

```powershell
dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release --filter "FullyQualifiedName~MainViewModelP2pTests|FullyQualifiedName~MainWindowLayoutTests"
git diff --check
```

Expected: selected target count, multi-selection, offline clearing, and layout tests pass.

---

### Task 4: Add the immediate 10-color theme picker

**Files:**
- Create: `src/PcBridge.Client/Appearance/ThemePalette.cs`
- Create: `src/PcBridge.Client/Appearance/ThemeColorMath.cs`
- Create: `src/PcBridge.Client/Appearance/ThemeManager.cs`
- Create: `src/PcBridge.Client/ViewModels/ThemeOptionViewModel.cs`
- Modify: `src/PcBridge.Core/Security/PortableProfile.cs`
- Modify: `src/PcBridge.Client/ViewModels/MainViewModel.cs`
- Modify: `src/PcBridge.Client/Styles/Theme.xaml`
- Modify: `src/PcBridge.Client/MainWindow.xaml:824-843`
- Create: `tests/PcBridge.Client.Tests/ThemePaletteTests.cs`
- Modify: `tests/PcBridge.Core.Tests/PortableProfileMigrationTests.cs`
- Modify: `tests/PcBridge.Client.Tests/MainWindowLayoutTests.cs`

**Interfaces:**
- Produces: `ThemePalette.All`, `ThemePalette.Get(string key)`, `ThemeColorMath.Blend(Color, Color, double)`, `ThemeManager.Apply(ResourceDictionary, ThemePalette)`, `ThemeOptionViewModel`, `MainViewModel.SelectThemeCommand`, and optional `PortableProfile.ThemeKey` defaulting to `toss-blue`.
- Consumes: WPF application resources and existing PIN-protected profile persistence.

- [ ] **Step 1: Write failing palette catalog tests**

```csharp
[Fact]
public void Catalog_contains_exactly_ten_unique_themes_with_toss_blue_default()
{
    Assert.Equal(10, ThemePalette.All.Count);
    Assert.Equal(10, ThemePalette.All.Select(theme => theme.Key).Distinct().Count());
    Assert.Equal("toss-blue", ThemePalette.Default.Key);
}

[Theory]
[InlineData("missing")]
[InlineData("")]
public void Unknown_theme_falls_back_to_toss_blue(string key)
{
    Assert.Equal(ThemePalette.Default, ThemePalette.Get(key));
}
```

- [ ] **Step 2: Run palette tests and verify RED**

Run:

```powershell
dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release --filter FullyQualifiedName~ThemePaletteTests
```

Expected: compile failure because the appearance classes do not exist.

- [ ] **Step 3: Implement the centralized palette catalog**

Define each palette with these fields:

```csharp
public sealed record ThemePalette(
    string Key,
    string DisplayName,
    Color Accent,
    Color AccentHover,
    Color AccentSoft,
    Color AccentBorder,
    Color Header,
    Color OnAccent);
```

Create exactly the ten keys and base accent values from the spec. Build the remaining tokens centrally with these deterministic rules:

```csharp
AccentHover = ThemeColorMath.Blend(Accent, Colors.Black, 0.18);
AccentSoft = ThemeColorMath.Blend(Accent, Colors.White, 0.91);
AccentBorder = ThemeColorMath.Blend(Accent, Colors.White, 0.72);
Header = ThemeColorMath.Blend(Accent, Colors.Black, 0.55);
OnAccent = Colors.White;
```

`Blend(left, right, amount)` linearly interpolates each sRGB byte and clamps `amount` to 0–1. Add a test using WCAG relative luminance that requires `ContrastRatio(Accent, OnAccent) >= 4.5` for all ten base colors. Do not scatter raw theme colors through XAML or ViewModels.

- [ ] **Step 4: Add backward-compatible profile persistence tests**

Extend `PortableProfile` with a trailing optional parameter:

```csharp
string ThemeKey = "toss-blue"
```

Add a test that unlocks or deserializes a profile created without `ThemeKey` and asserts `toss-blue`. Add another that saves `purple`, reloads the vault, and asserts `purple` without changing identity or trust.

- [ ] **Step 5: Apply theme resources dynamically**

`ThemeManager.Apply` must replace these resource keys on the UI thread:

```text
AccentBrush
AccentHoverBrush
AccentSoftBrush
AccentBorderBrush
HeaderBrush
OnAccentBrush
```

Convert accent-dependent `StaticResource` references to `DynamicResource` so existing controls update immediately. Keep `DangerBrush`, `SuccessBrush`, and warning colors semantic and unchanged.

- [ ] **Step 6: Add immediate selection and persistence**

Define `ThemeOptionViewModel` with `Key`, `DisplayName`, `SwatchBrush`, and mutable `IsSelected`. Expose ten options through `IReadOnlyList<ThemeOptionViewModel> ThemeOptions` and one `SelectThemeCommand` accepting a `ThemeOptionViewModel`. The command applies the chosen palette before awaiting profile persistence. If saving fails, restore the previous theme and show a nearby error message; never leave the screen showing a theme that was not saved.

- [ ] **Step 7: Add the settings color picker**

Use a single-select `RadioButton` group styled as ten 44×44 circular swatches in a five-column `UniformGrid`. The selected swatch contains a check glyph and a visible outer ring. Bind accessible name and tooltip to `DisplayName`. Do not open the Windows free-form color dialog.

- [ ] **Step 8: Add layout and catalog regression assertions**

Assert the settings XAML includes `테마 컬러`, exactly one bound theme items source, single-select radio semantics, a check indicator, and no free-form color input. Assert the palette catalog contains exactly ten entries.

- [ ] **Step 9: Run theme/profile tests and diff check**

Run:

```powershell
dotnet test tests/PcBridge.Core.Tests/PcBridge.Core.Tests.csproj -c Release --filter FullyQualifiedName~PortableProfileMigrationTests
dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release --filter "FullyQualifiedName~ThemePaletteTests|FullyQualifiedName~MainWindowLayoutTests"
git diff --check
```

Expected: all selected tests pass.

---

### Task 5: Exercise accepted-transfer rendering and large-file behavior

**Files:**
- Modify: `tests/PcBridge.Client.Tests/P2pTransferCoordinatorTests.cs`
- Modify: `tests/PcBridge.Client.Tests/PayloadPreparerTests.cs`
- Modify: `tests/PcBridge.Client.Tests/TransferItemViewModelTests.cs`
- Update after runtime evidence: `design-qa.md`

**Interfaces:**
- Consumes: final transfer coordinator, payload preparer, active transfer ViewModel, and both progress card templates.
- Produces: automated size/name/count regressions and runtime evidence from two exact published instances.

- [ ] **Step 1: Add a 128MiB coordinator regression**

Create a deterministic temporary source using `FileStream.SetLength(128L * 1024 * 1024)` and transfer it through the existing fake P2P transport. Assert receiver acceptance precedes the first chunk, completion occurs, received length is 128MiB, SHA-256 matches, and progress reaches 100 without unbounded buffered chunks.

- [ ] **Step 2: Add multi-file display-name regression coverage**

Prepare three selected files and assert the ZIP payload display name starts with the first selected file's base name, does not start with `보낼파일-`, `FileCount` equals 3, and `BundleSummaryText` is `파일 3개 · ZIP 묶음`.

- [ ] **Step 3: Run targeted transfer tests**

Run:

```powershell
dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release --filter "FullyQualifiedName~P2pTransferCoordinatorTests|FullyQualifiedName~PayloadPreparerTests|FullyQualifiedName~TransferItemViewModelTests"
```

Expected: all selected tests pass without excessive memory growth or timeout.

- [ ] **Step 4: Publish to an isolated staging folder**

Run:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/publish-portable.ps1 -OutputRoot artifacts/.staging-next-build
```

Expected: staging contains `PCBridge.exe`, `P2pAssets`, and instructions; no `.pcbridge`, `다운로드`, relay executable, or server executable is present in the ZIP.

- [ ] **Step 5: Render the real accepted-transfer path**

Launch two copies from separate staging directories with test-only profiles. On A, select B and send a 1KB file. On B, press `받기`. Verify both active progress cards render, switch `보내기 → 전송 현황 → 보내기` twenty times, and confirm no `PC Bridge 오류` dialog and no new `XamlParseException` in either log.

- [ ] **Step 6: Run the manual transfer matrix**

Using the same two staging builds, verify:

1. 1KB single file: accept and complete.
2. Three-file selection: badge, first-name ZIP, accept, hash, and saved filename.
3. 128MiB or larger ZIP: accept, progress, speed, ETA, tab switching, completion, and hash.
4. Rejected request: no file bytes and no download.
5. Receiver closes before send: sender changes to offline/direct unavailable and cannot start a fallback transfer.

- [ ] **Step 7: Inspect logs before declaring runtime pass**

Count exception headers in both staging `.pcbridge/hosts/<HostKey>/logs` directories. Expected: zero new fatal exceptions for the test period. Record test filenames, sizes, hashes, start/completion times, and screenshots in `design-qa.md`.

---

### Task 6: Full regression, safe publish, and same-version A/B handoff

**Files:**
- Modify after evidence: `design-qa.md`
- Modify after evidence: `README.md`
- Update product files without deleting state: `artifacts/PCBridge-Portable/PCBridge.exe`
- Update product assets: `artifacts/PCBridge-Portable/P2pAssets/`
- Update product docs: `artifacts/PCBridge-Portable/사용설명서.md`

**Interfaces:**
- Consumes: verified staging build from Task 5.
- Produces: one user-ready portable artifact and the SHA-256 that A and B must match.

- [ ] **Step 1: Run the complete automated suite and Release build**

Run:

```powershell
dotnet test PcBridge.slnx -c Release --no-restore
dotnet build PcBridge.slnx -c Release --no-restore
git diff --check
```

Expected: every test passes; build reports 0 warnings and 0 errors.

- [ ] **Step 2: Record current standard artifact state without reading secrets**

Record existence, size, and hashes for the current executable and product assets, plus only the existence of `.pcbridge` and `다운로드`:

```powershell
Get-FileHash artifacts/PCBridge-Portable/PCBridge.exe -Algorithm SHA256
Test-Path artifacts/PCBridge-Portable/.pcbridge
Test-Path artifacts/PCBridge-Portable/다운로드
```

- [ ] **Step 3: Stop only the exact standard artifact process**

Resolve `ExecutablePath` with `Win32_Process` and stop only the PID whose full path equals `artifacts/PCBridge-Portable/PCBridge.exe`. Do not stop other `PCBridge.exe` builds by process name alone.

- [ ] **Step 4: Publish product files while preserving state**

Use `scripts/publish-portable.ps1` for the final `artifacts` output. Do not recursively delete the standard artifact. Confirm `.pcbridge` and `다운로드` still exist after overwrite.

- [ ] **Step 5: Compare staging and final hashes**

Compare SHA-256 for `PCBridge.exe`, `P2pAssets/engine.html`, and `P2pAssets/peerjs.min.js`. Expected: staging and standard product files match exactly.

- [ ] **Step 6: Update QA status from evidence**

Only after Tasks 1-5 and full regression pass, change `design-qa.md` from `release blocked` to `passed`, include exact test counts, build warning/error counts, actual two-PC transfer matrix, log exception count, and final executable SHA-256.

- [ ] **Step 7: Handoff the same build to A and B**

On each PC, close the app and replace `PCBridge.exe`, `P2pAssets`, and `사용설명서.md`. Preserve that PC's `.pcbridge` and `다운로드`. Compute SHA-256 of both installed `PCBridge.exe` files and require equality before the final transfer test. Existing PIN and trust should work without re-pairing.

- [ ] **Step 8: Run the final user-data-preserving smoke test**

Unlock both existing profiles, confirm saved device names/trust/history, verify theme restoration, confirm automatic `전송 가능`, send one small file A→B and B→A, accept both, and confirm no new crash log entries.
