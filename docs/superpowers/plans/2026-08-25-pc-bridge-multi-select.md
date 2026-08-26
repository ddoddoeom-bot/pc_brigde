# PC Bridge Multi-Select Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking. Execute inline because this workspace does not authorize subagent delegation.

**Goal:** Implement the approved option-one recipient card multi-selection and prepare one payload for all selected recipients.

**Architecture:** Keep selection state on `DeviceSelectionViewModel`, expose bulk-selection commands from `MainViewModel`, and replace the single-choice radio template with a keyboard-accessible toggle card. Move payload preparation outside the recipient loop so each transfer request reuses one prepared payload while remaining independently accepted and tracked.

**Tech Stack:** .NET 8, WPF, xUnit 2.5.3.

**Spec:** `docs/superpowers/specs/2026-08-25-pc-bridge-multi-select-installer-design.md`

## Global Constraints

- Keep the corrected `SidebarTabItemStyle` dimensions at `Margin="2,7,2,7"`, `BorderThickness="2"`, and `Padding="11,0"`.
- Do not auto-select a sole online PC.
- Only devices where `CanSelect == true` may be selected.
- Do not add automatic download or change direct-only P2P behavior.
- Do not commit because the user did not request repository history changes.

---

### Task 1: Lock selection behavior with failing ViewModel tests

**Files:**
- Modify: `tests/PcBridge.Client.Tests/MainViewModelP2pTests.cs`
- Modify: `src/PcBridge.Client/ViewModels/MainViewModel.cs`

**Interfaces:**
- Produces: `SelectAllDestinationsCommand`, `ClearDestinationSelectionCommand`, `CanSelectAnyDestination`, `CanClearDestinationSelection`.

- [ ] Add tests proving a sole selectable device starts unselected, bulk select chooses every `CanSelect` device, bulk clear clears all devices, an offline transition clears selection, and the summary uses `<first name> 외 N대`.
- [ ] Run the targeted tests and confirm the old auto-selection/summary behavior fails.
- [ ] Remove `_automaticallySelectedDeviceId` and automatic reconciliation; add synchronous commands that select or clear all valid destinations.
- [ ] Raise selection properties and command availability whenever collection, presence, relation, or selection changes.
- [ ] Re-run targeted tests and confirm they pass.

### Task 2: Prepare one payload for multiple recipients

**Files:**
- Modify: `src/PcBridge.Client/ViewModels/MainViewModel.cs`
- Modify: `tests/PcBridge.Client.Tests/MainViewModelP2pTests.cs`

**Interfaces:**
- Consumes: `PayloadPreparer.PrepareAsync(IReadOnlyList<string>, IProgress<PayloadPreparationProgress>?)`.
- Produces: one `PreparedPayload` reused by all `P2pTransferCoordinator.OfferAsync` calls.

- [ ] Add a test seam or injectable payload preparer contract and a failing test with two recipients asserting one preparation and two offers.
- [ ] Move `PrepareAsync` before the recipient loop and report one preparation operation instead of one per recipient.
- [ ] Keep per-recipient relation validation, outgoing transfer card creation, acceptance, progress, cancellation, and history independent.
- [ ] Re-run the targeted transfer tests and the whole client test project.

### Task 3: Implement the selected option-one card UI

**Files:**
- Modify: `src/PcBridge.Client/MainWindow.xaml`
- Modify: `src/PcBridge.Client/Styles/Theme.xaml`
- Modify: `tests/PcBridge.Client.Tests/MainWindowLayoutTests.cs`

**Interfaces:**
- Consumes: `DeviceSelectionViewModel.IsSelected`, `CanSelect`, `PresenceText`; bulk commands and count from Task 1.
- Produces: `QuickSendDeviceList` with one full-card `CheckBox` per device and two accessible bulk buttons.

- [ ] Replace the obsolete radio-layout test with a failing test that requires a checkable full card, no `GroupName`, bulk buttons, selection count, and preserved tab outline dimensions.
- [ ] Add a focused `DeviceSelectionCheckBox` template using theme brushes, a visible check glyph, disabled state, and focus state without changing sidebar styles.
- [ ] Add small `전체 선택` and `전체 해제` buttons beside the section title and bind availability explicitly.
- [ ] Render selected, unselected, online, offline, empty, one-device, and four-device states at 1045×849.
- [ ] Compare the selected design reference and runtime screenshot together; correct clipping, spacing, and four-sided borders.

### Task 4: Verify multi-select regression safety

**Files:**
- Modify if needed: `docs/QA_INCIDENT_2026-08-25_TAB_STROKE.md`
- Modify if needed: `design-qa.md`

- [ ] Run `dotnet test tests/PcBridge.Client.Tests/PcBridge.Client.Tests.csproj -c Release`.
- [ ] Run `dotnet test PcBridge.slnx -c Release`.
- [ ] Run `git diff --check`.
- [ ] Confirm `TabOutline` remains `Margin="2,7,2,7"`, `BorderThickness="2"`, `Padding="11,0"` and visually has all four sides.
