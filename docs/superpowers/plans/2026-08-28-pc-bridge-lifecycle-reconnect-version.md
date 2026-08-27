# PC Bridge Lifecycle, Reconnect, and Version Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 전송 중 종료를 안전하게 만들고, 저장된 신뢰 PC가 PIN 해제 후 자동 재연결되어 양방향 수동 승인 전송을 수행하며, 모든 배포 버전을 0.3 단일 원천으로 통합한다.

**Architecture:** `P2pRuntimeController`가 세션과 전송 코디네이터의 시작·종료 순서를 소유하고, 전송 코디네이터는 자체 종료 토큰과 활성 작업 대기를 제공한다. 기존 안정 Peer ID·서명 인증·저빈도 재시도 모니터를 유지하되 실제 vault 냉간 재시작과 양방향 전송으로 계약을 검증한다. 제품 버전은 `Directory.Build.props`에서 클라이언트·WiX·UI·배포 스크립트로 전달한다.

**Tech Stack:** .NET 8, C# 12, WPF, WebView2, PeerJS/WebRTC, xUnit, WiX Toolset 5, PowerShell

**Spec:** `docs/superpowers/specs/2026-08-28-pc-bridge-lifecycle-reconnect-version-design.md`

## Global Constraints

- 실제 파일 데이터는 암호화하지 않는다.
- TURN/파일 중계 서버를 추가하지 않고 직접 P2P만 허용한다.
- 자동 다운로드하지 않으며 수신자는 항상 받기 또는 거절을 선택한다.
- PIN은 장치별 숫자 8자리다.
- 일반 빌드·테스트는 버전을 올리지 않고 공식 배포 명령만 0.1 올린다.
- 기존 미커밋 UI·아이콘·QA 문서 변경을 보존한다.
- 새 프로덕션 의존성을 추가하지 않는다.

---

### Task 1: 전송 코디네이터의 비동기 종료 계약

**Files:**
- Modify: `src/PcBridge.Client/P2p/P2pTransferCoordinator.cs`
- Test: `tests/PcBridge.Client.Tests/P2pTransferCoordinatorTests.cs`

**Interfaces:**
- Produces: `ValueTask DisposeAsync()`가 모든 추적 작업을 종료한 뒤 반환하는 계약
- Produces: 송신 창 대기가 종료 토큰으로 빠져나오는 동작

- [ ] 전송 chunk 쓰기를 지연시키는 테스트 더블로 활성 수신 작업을 만든 뒤 `DisposeAsync`가 작업 완료 전 반환하지 않는 실패 테스트를 작성한다.
- [ ] 테스트를 단독 실행해 현재 구현이 즉시 반환하거나 폐기된 gate를 사용하는 이유로 실패하는지 확인한다.
- [ ] 전송 코디네이터에 종료 토큰, 단일 dispose 작업, ACK 대기 해제, 활성 작업 대기를 구현한다.
- [ ] 종료 취소가 `BackgroundError`나 실패 상태로 보고되지 않고 `.partial`을 유지하는 테스트를 추가한다.
- [ ] 전송 코디네이터 테스트 전체를 실행한다.

### Task 2: P2P 실행 컨트롤러와 ViewModel 비동기 종료

**Files:**
- Create: `src/PcBridge.Client/P2p/P2pRuntimeController.cs`
- Modify: `src/PcBridge.Client/ViewModels/MainViewModel.cs`
- Modify: `src/PcBridge.Client/MainWindow.xaml.cs`
- Test: `tests/PcBridge.Client.Tests/P2pRuntimeControllerTests.cs`
- Test: `tests/PcBridge.Client.Tests/MainViewModelP2pTests.cs`

**Interfaces:**
- Produces: `P2pRuntimeController.Session`, `P2pRuntimeController.Transfers`, `DisposeAsync()`
- Produces: `MainViewModel.DisposeAsync()`와 동시 호출에도 한 번만 실행되는 종료 계약

- [ ] 테스트용 session/transfer dispose probe로 전송 계층이 끝난 후 세션이 폐기되는 실패 테스트를 작성한다.
- [ ] 테스트 실패를 확인한다.
- [ ] 실행 컨트롤러가 transport/session/transfer를 생성·소유하고 올바른 순서로 종료하도록 구현한다.
- [ ] `MainViewModel`을 `IAsyncDisposable`로 전환하고 잠금·재시작·종료가 같은 `StopP2pAsync` 경로를 사용하도록 변경한다.
- [ ] `Window_Closing`을 재진입 방지 비동기 종료로 바꾸고 정리가 끝난 뒤 실제 창을 닫는다.
- [ ] 관련 ViewModel·트레이·수명주기 테스트를 실행한다.

### Task 3: 승인 프로필 저장 직렬화와 실제 vault 냉간 재연결

**Files:**
- Modify: `src/PcBridge.Client/ViewModels/MainViewModel.cs`
- Modify: `src/PcBridge.Client/P2p/P2pSessionCoordinator.cs`
- Test: `tests/PcBridge.Client.Tests/MainViewModelP2pTests.cs`
- Test: `tests/PcBridge.Client.Tests/P2pSessionCoordinatorTests.cs`
- Test: `tests/PcBridge.Client.Tests/P2pEndToEndTests.cs`

**Interfaces:**
- Produces: 프로필 변경 저장 작업을 잠금/종료가 기다리는 계약
- Consumes: vault의 `P2pIdentity`와 `TrustedPeers`

- [ ] 승인 직후 종료해도 마지막 `ProfileChanged` 프로필이 vault에서 다시 열리는 실패 테스트를 작성한다.
- [ ] 실패를 확인한 뒤 프로필 저장을 직렬화하고 종료가 마지막 저장을 기다리도록 구현한다.
- [ ] 양쪽 프로필을 서로 다른 vault에 저장하고 다시 `UnlockAsync`로 읽어 새 세션을 만드는 인터넷 E2E를 작성한다.
- [ ] 새 세션이 초대 코드 없이 상호 인증되는지 확인한다.
- [ ] 같은 E2E에서 A→B 요청·수락·SHA-256 완료 후 B→A를 반복한다.
- [ ] 모니터 종료가 실제 monitor task를 기다리도록 session dispose를 보강하고 기존 저메모리/중복 연결 테스트를 실행한다.

### Task 4: 제품 버전 단일 원천과 설정 UI

**Files:**
- Modify: `Directory.Build.props`
- Modify: `src/PcBridge.Client/PcBridge.Client.csproj`
- Modify: `src/PcBridge.Client/app.manifest`
- Modify: `installer/PcBridge.Installer/Package.wxs`
- Modify: `installer/PcBridge.Installer/PcBridge.Installer.wixproj`
- Create: `src/PcBridge.Client/Distribution/AppVersionInfo.cs`
- Modify: `src/PcBridge.Client/ViewModels/MainViewModel.cs`
- Modify: `src/PcBridge.Client/MainWindow.xaml`
- Test: `tests/PcBridge.Client.Tests/ApplicationIconTests.cs`
- Test: `tests/PcBridge.Client.Tests/MainWindowLayoutTests.cs`

**Interfaces:**
- Produces: 단일 MSBuild 속성 `PcBridgeVersion=0.3.0`; 화면의 `0.3`은 어셈블리 메타데이터에서 파생
- Produces: `MainViewModel.VersionDisplayText`

- [ ] 실제 빌드 산출물의 product/file/informational version과 UI 표시를 검증하는 실패 테스트를 작성한다.
- [ ] 실패를 확인한다.
- [ ] 공통 속성을 정의하고 클라이언트와 WiX가 이를 소비하도록 중복 숫자를 제거한다.
- [ ] `AppVersionInfo`가 어셈블리 정보 버전에서 `버전 0.3`을 만들고 ViewModel이 노출하도록 구현한다.
- [ ] 개발자 이메일 카드에 버전 텍스트를 배치하고 기존 레이아웃/접근성 테스트를 실행한다.

### Task 5: 공식 0.1 증가와 통합 배포

**Files:**
- Create: `scripts/increment-release-version.ps1`
- Create: `scripts/publish-release.ps1`
- Modify: `scripts/publish-portable.ps1`
- Modify: `scripts/publish-installer.ps1`
- Test: `tests/PcBridge.Client.Tests/ReleaseVersionScriptTests.cs`

**Interfaces:**
- Produces: `increment-release-version.ps1 -VersionProps <path>`가 `0.3.0`을 `0.4.0`으로 한 번 변경
- Produces: `publish-release.ps1`가 한 번 증가 후 포터블과 MSI를 같은 버전으로 게시

- [ ] 임시 props 파일에 스크립트를 실행해 0.3→0.4가 되고 두 번째 실행은 0.4→0.5가 되는 실패 테스트를 작성한다.
- [ ] 실패를 확인한 뒤 XML 파싱 기반 증가 스크립트를 구현한다.
- [ ] 통합 게시 스크립트가 증가를 한 번만 수행하고 두 기존 게시 스크립트를 호출하도록 구현한다.
- [ ] 개별 게시 스크립트가 버전을 변경하지 않는지 테스트한다.
- [ ] 스크립트 테스트 전체를 실행한다.

### Task 6: 회귀·UI·배포 산출물 검증

**Files:**
- Modify: `README.md`
- Modify: `design-qa.md`
- Modify: `docs/EXCEPTION_QA_CHECKLIST.md`
- Modify: `docs/NEXT_BUILD_TODO.md`

**Interfaces:**
- Consumes: Task 1~5의 전체 동작과 빌드 속성

- [ ] `dotnet test PcBridge.slnx -c Release`로 전체 테스트를 실행한다.
- [ ] `dotnet build PcBridge.slnx -c Release`로 경고와 오류를 확인한다.
- [ ] 현재 0.3을 증가시키지 않는 개별 포터블·설치 게시 스크립트를 실행한다.
- [ ] ZIP에 실행 파일 하나와 P2P 자산만 있고 vault/다운로드/서버 파일이 없는지 확인한다.
- [x] EXE product/file version이 0.3 계열이고 MSI 호환 버전 1.3.0이 같은 원본에서 파생되는지 실제 산출물에서 읽는다.
- [ ] UI harness 또는 실제 앱 렌더로 설정 카드의 `버전 0.3`, 기존 탭 스트로크, 아이콘과 테마가 깨지지 않았는지 확인한다.
- [ ] QA·README에 자동 재연결, 종료 안전성, 버전 배포 절차와 검증 결과를 기록한다.
