# PC Bridge 1.0 Store Release Implementation Plan

> **For Codex:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task, superpowers:test-driven-development for every behavior change, and superpowers:verification-before-completion before any completion claim.

**Goal:** PC Bridge의 기존 신뢰 관계와 P2P 파일 전송을 보존하면서 제품 버전 1.0.0, 한국어/영어 UI, 단순화된 연결 UX, Microsoft Store용 MSIX와 상업 배포 문서·검증 증거를 완성한다.

**Architecture:** 도메인 모델의 호스트/게스트·연결 공간 구조는 호환성을 위해 유지하되 일반 UI에서는 `연결된 PC`로 번역한다. `Directory.Build.props`를 유일한 제품 버전 원본으로 사용하고, 명시적 버전 설정 스크립트가 MSI·Portable·MSIX 빌드에 같은 값을 공급한다. 설치형 MSI와 Store MSIX는 `%LOCALAPPDATA%\PCBridge`의 기존 Vault v2 데이터를 공유하며, MSIX 패키지 식별자는 Partner Center 값이 주입될 때만 제출용 빌드를 허용한다.

**Tech Stack:** .NET 8, WPF, C# 12, xUnit, PowerShell, WiX MSI, Windows SDK MakeAppx/SignTool/App Certification Kit.

---

## 출시 차단요소와 처리 원칙

| 차단요소 | 1.0에서의 처리 | 완료 증거 |
| --- | --- | --- |
| 0.9에서 자동 증가하면 0.10이 되는 버전 스크립트 | 명시적 `1.0.0` 설정으로 교체하고 일반 빌드는 버전을 변경하지 않음 | 스크립트 행위 테스트와 세 배포물의 버전 일치 |
| 한국어 하드코딩 및 영어 UI 부재 | 리소스 기반 ko-KR/en-US 런타임 전환, 선택 언어 Vault 저장 | 리소스 테스트, 언어 전환 UI 스모크 캡처 |
| 호스트/게스트/연결 공간 용어 노출 | 일반 경로는 `연결된 PC`, `PC 연결하기`, `연결 해제`; 상세 구조는 고급 관리에만 노출 | 레이아웃/문구 테스트와 UI 캡처 |
| Microsoft Store용 MSIX 부재 | x64 full-trust MSIX 프로젝트·매니페스트·재현 가능한 빌드 스크립트 추가 | MakeAppx 성공, 패키지 내용 검사, WACK 보고서 |
| Partner Center 식별자 미확정 | 제출 빌드는 Name/Publisher/DisplayName 미입력 시 즉시 실패 | 음수/양수 스크립트 테스트 |
| 코드 서명·SmartScreen 신뢰 | Store 패키지는 Microsoft 서명 경로, MSI/Portable은 신뢰 인증서 없이는 공식 릴리스 금지 | 서명 검사 결과 또는 외부 차단 기록 |
| 개인정보처리방침·약관·지원 페이지 부재 | 한국어/영어 문서와 게시 가능한 URL 대상 원고 작성 | 문서 리뷰, 링크 체크 결과 |
| Store 목록 자료·스크린샷 부재 | ko-KR/en-US 설명, 키워드, 1366×768 이상 실제 UI 스크린샷 세트 작성 | 파일 규격 검사와 목록 체크리스트 |
| 업그레이드/데이터 보존 미검증 | 0.9 Vault v2에서 1.0 MSI/MSIX 경로·신뢰·기록 보존 검증 | 자동 마이그레이션 테스트 + 물리 PC 체크리스트 |
| 두 PC·다중 PC·재시작 실환경 검증 필요 | 자동화 가능한 부분은 테스트, NAT가 다른 물리 PC는 서명된 후보 빌드로 최종 검증 | 실환경 결과표; 미실행 시 출시 차단으로 유지 |
| WACK/스토어 인증 미검증 | 로컬 WACK 실행 후 실패 0건, Partner Center 인증은 계정 제출 단계로 분리 | WACK XML/HTML, Partner Center 결과 |
| 보안·의존성·라이선스 증거 부족 | 테스트, 패키지 해시, 의존성/OSS 고지, 비밀정보 스캔, 보안 기준표 갱신 | 릴리스 증거 번들 |

## Task 1: 로드맵과 상업 배포 문서를 1.0 실행 상태로 갱신

**Files:**
- Modify: `docs/ROADMAP.md`
- Modify: `docs/COMMERCIAL_RELEASE_CHECKLIST.md`
- Modify: `docs/COMMERCIAL_RELEASE_HANDOFF.md`
- Modify: `docs/COMMERCIAL_SECURITY_BASELINE.md`
- Create: `docs/release/V1_RELEASE_EVIDENCE.md`

1. 현재 문서의 “다음 저장소/다음 세션” 표현을 제거하고 v1.0, v1.1, v1.2, v1.3 범위를 확정한다.
2. 위 차단요소 표를 로드맵 체크박스에 연결하고 담당 주체를 `로컬 구현`, `물리 PC`, `Partner Center`로 나눈다.
3. `V1_RELEASE_EVIDENCE.md`에 각 게이트의 명령, 날짜, 결과 파일, 통과/차단 상태를 기록할 표를 만든다.
4. `rg -n "다음 (저장소|세션)|추후 구현" docs`로 모순을 확인하고, 미래 버전 항목 외 잔여 문구를 정리한다.
5. Commit: `docs: activate PC Bridge 1.0 release roadmap`

## Task 2: 버전 1.0.0 단일 원본과 명시적 릴리스 파이프라인

**Files:**
- Modify: `Directory.Build.props`
- Create: `scripts/set-release-version.ps1`
- Modify: `scripts/increment-release-version.ps1`
- Modify: `scripts/publish-release.ps1`
- Modify: `src/PcBridge.Client/Distribution/AppVersionInfo.cs`
- Modify: `tests/PcBridge.Client.Tests/ReleaseVersionScriptTests.cs`
- Create: `tests/PcBridge.Client.Tests/AppVersionInfoTests.cs`

1. 실패 테스트: `0.9.0 -> 1.0.0` 명시 설정, 잘못된 SemVer 거부, 빌드 스크립트 무단 증가 없음, Portable/MSI/MSIX 동일 버전을 검증한다.
2. 테스트를 실행해 기존 자동 minor 증가가 실패 원인임을 확인한다.
3. `set-release-version.ps1 -Version 1.0.0`을 원자적 파일 교체·SemVer 검증 방식으로 구현한다.
4. `publish-release.ps1 -Version 1.0.0`이 먼저 버전을 설정한 뒤 각 배포 스크립트에 같은 버전을 전달하도록 바꾸고, `-Version` 없이는 현재 버전을 그대로 사용한다.
5. 화면 버전 표시는 `버전 1.0.0`/`Version 1.0.0`으로 patch까지 표현한다.
6. 관련 테스트를 통과시키고 `Directory.Build.props`를 `1.0.0`으로 설정한다.
7. Commit: `build: establish explicit 1.0.0 version pipeline`

## Task 3: 프로필 호환 언어 설정과 지역화 서비스

**Files:**
- Modify: `src/PcBridge.Core/Security/PortableProfile.cs`
- Modify: `src/PcBridge.Core/Security/PortableProfileMigrator.cs`
- Create: `src/PcBridge.Client/Localization/ILocalizationService.cs`
- Create: `src/PcBridge.Client/Localization/LocalizationService.cs`
- Create: `src/PcBridge.Client/Localization/LocExtension.cs`
- Create: `src/PcBridge.Client/Localization/ConnectionCopy.cs`
- Create: `src/PcBridge.Client/Resources/Strings.resx`
- Create: `src/PcBridge.Client/Resources/Strings.ko-KR.resx`
- Create: `src/PcBridge.Client/Resources/Strings.en-US.resx`
- Modify: `src/PcBridge.Client/App.xaml.cs`
- Modify: `tests/PcBridge.Core.Tests/PortableProfileMigrationTests.cs`
- Create: `tests/PcBridge.Client.Tests/LocalizationServiceTests.cs`

1. 실패 테스트: 구 프로필은 OS 지원 언어로 기본화되고, `ko-KR`/`en-US`만 저장하며, 잘못된 문화권은 안전하게 영어로 정규화한다.
2. 실패 테스트: 리소스 키가 두 언어에서 모두 존재하고 포맷 자리표시자 개수가 일치하는지 검증한다.
3. `CultureName`을 optional record parameter로 끝에 추가해 기존 JSON과 생성자 호출 호환성을 보존한다.
4. `ILocalizationService`의 인덱서, `CultureName`, `SetCulture`, `PropertyChanged`를 구현하고 WPF Binding용 `LocExtension`을 만든다.
5. 연결 역할에 의존하지 않는 일반 사용자 문구를 `ConnectionCopy`로 한곳에 정의한다.
6. 테스트 통과 후 commit: `feat: add profile-compatible Korean and English localization`

## Task 4: 전체 UI 지역화와 연결 UX 단순화

**Files:**
- Modify: `src/PcBridge.Client/MainWindow.xaml`
- Modify: `src/PcBridge.Client/MainWindow.xaml.cs`
- Modify: `src/PcBridge.Client/ViewModels/MainViewModel.cs`
- Modify: `src/PcBridge.Client/Services/NotificationService.cs`
- Modify: `src/PcBridge.Client/Services/ProfilePersistenceQueue.cs`
- Modify: `tests/PcBridge.Client.Tests/MainWindowLayoutTests.cs`
- Modify: `tests/PcBridge.Client.Tests/MainViewModelP2pTests.cs`
- Create: `tests/PcBridge.Client.Tests/LocalizationCoverageTests.cs`

1. 실패 테스트: 언어 변경이 프로필 저장 큐에 기록되고 재실행 후 복원되는지 검증한다.
2. 실패 테스트: 일반 화면에 `호스트`, `게스트`, `연결 공간 참여`가 노출되지 않고 `연결된 PC` 중심 조작이 존재하는지 검증한다.
3. XAML `Text`, `Content`, `Header`, `ToolTip`, 접근성 이름을 리소스 바인딩으로 이전한다.
4. ViewModel/알림/대화상자의 사용자 표시 문구를 지역화 서비스로 이전한다. 로그용 기술 식별자와 프로토콜 필드는 번역하지 않는다.
5. 설정에 작고 명확한 `한국어 | English` 선택을 추가하고 즉시 UI를 갱신한다.
6. 연결 세부 관리는 `고급 연결 관리`로 접어 두며, 일반 보내기 화면은 이미 신뢰한 PC의 온라인/오프라인과 선택만 표시한다.
7. 키보드, focus, 1044×848 고정 레이아웃, 기존 탭 테두리와 스크롤 회귀를 테스트하고 렌더링한다.
8. Commit: `feat: localize and simplify trusted PC connection UX`

## Task 5: Store MSIX 패키징과 설치형 데이터 연속성

**Files:**
- Create: `installer/PcBridge.StorePackage/PcBridge.StorePackage.proj`
- Create: `installer/PcBridge.StorePackage/AppxManifest.template.xml`
- Create: `installer/PcBridge.StorePackage/README.md`
- Create: `installer/PcBridge.StorePackage/Assets/*`
- Create: `scripts/publish-store.ps1`
- Create: `tests/PcBridge.Client.Tests/StorePackageScriptTests.cs`
- Modify: `src/PcBridge.Client/Distribution/DistributionMode.cs`
- Modify: `src/PcBridge.Client/Distribution/RuntimePathProvider.cs`
- Modify: `tests/PcBridge.Client.Tests/RuntimePathProviderTests.cs`
- Modify: `scripts/publish-release.ps1`

1. 실패 테스트: 제출 모드에서 Partner Center Name/Publisher 누락 시 패키징 전에 실패한다.
2. 실패 테스트: 개발 MSIX와 MSI가 같은 installed data/download 경로를 쓰고 portable만 실행 폴더 격리를 유지한다.
3. x64, Windows 10/11, `runFullTrust`만 선언한 manifest template과 MSBuild wrapper를 만든다. Share Target·Explorer 확장은 1.0에서 넣지 않는다.
4. `publish-store.ps1`이 `dotnet publish`, manifest 치환, asset 검증, MakeAppx 실행, SHA-256 생성을 재현 가능하게 수행하도록 구현한다.
5. `-StoreSubmission`은 placeholder identity, unsigned local certificate, 1.0과 다른 버전을 거부한다.
6. `publish-release.ps1`이 portable, MSI, MSIX를 같은 명시 버전으로 생성하도록 확장한다.
7. 테스트와 개발 MSIX 패키징을 통과시키고 commit: `build: add Microsoft Store MSIX packaging`

## Task 6: 법무·Store 목록·지원·OSS 자료

**Files:**
- Create: `docs/legal/PRIVACY_POLICY.ko-KR.md`
- Create: `docs/legal/PRIVACY_POLICY.en-US.md`
- Create: `docs/legal/TERMS.ko-KR.md`
- Create: `docs/legal/TERMS.en-US.md`
- Create: `docs/legal/OPEN_SOURCE_NOTICES.md`
- Create: `docs/store/STORE_LISTING.ko-KR.md`
- Create: `docs/store/STORE_LISTING.en-US.md`
- Create: `docs/store/SUPPORT.md`
- Create: `docs/store/KNOWN_LIMITATIONS.md`
- Create: `docs/store/ASSET_MANIFEST.md`
- Create: `scripts/verify-store-assets.ps1`
- Create: `tests/PcBridge.Client.Tests/StoreAssetVerificationTests.cs`

1. 개인정보 수집 없음, PeerJS 신호 정보 교환, 실제 파일 직접 전송, 완료 파일 평문 저장, 수동 수락, 진단 로그 경로와 삭제법을 정확히 문서화한다.
2. 제품 설명은 “다른 네트워크의 신뢰한 개인 PC 간 직접 파일 전송”으로 고정하고 LocalSend를 비방하거나 기능을 과장하지 않는다.
3. 실제 UI 캡처용 ko/en 시나리오와 1366×768 이상 해상도, PNG 형식, 대표 화면 4장 이상을 manifest에 정의한다.
4. 실패 테스트 후 asset 검증 스크립트를 구현해 크기·형식·필수 파일·빈 URL placeholder를 차단한다.
5. OSS 패키지와 라이선스를 프로젝트 파일/lock 자료에서 추출해 고지한다.
6. Commit: `docs: add Store legal listing and support materials`

## Task 7: 전체 QA, 보안, 패키지, 출시 증거

**Files:**
- Modify: `docs/release/V1_RELEASE_EVIDENCE.md`
- Modify: `docs/QA_EXCEPTION_CHECKLIST.md`
- Modify: `docs/COMMERCIAL_RELEASE_CHECKLIST.md`
- Modify: `README.md`
- Create: `scripts/verify-v1-release.ps1`

1. `dotnet test PcBridge.slnx -c Release`를 실행하고 전체 통과 수를 기록한다.
2. `scripts/verify-v1-release.ps1`에 버전 일치, 금지 placeholder, 비밀정보 패턴, 패키지 존재·해시, 서명 상태, Store asset을 통합한다.
3. portable, MSI, 개발 MSIX를 새 artifact 폴더에 생성하고 각 실행 파일/패키지 버전과 해시를 기록한다.
4. UI harness로 ko/en 각 1044×848 화면을 렌더링해 아이콘, 탭 테두리, 그리드, hover contrast, scroll, 언어 전환을 실제 화면과 로그에서 확인한다.
5. Windows App Certification Kit을 MSIX에 실행하고 보고서를 증거 문서에 연결한다.
6. 자동화할 수 없는 물리 PC P2P 재시작·서로 다른 NAT·다중 선택·100MB+·다중 ZIP 테스트와 Partner Center 제출은 `BLOCKED-EXTERNAL`로 명시하며 통과 전에는 “출시 완료”로 표기하지 않는다.
7. `git diff --check`, `git status`, commit history를 검토하고 관련 없는 파일이 없는지 확인한다.
8. verification-before-completion skill을 수행하고 commit: `release: prepare PC Bridge 1.0.0 candidate`

## 1.0 이후 확정 로드맵

- **1.1:** Windows Share Target. 외부 요청을 단일 인스턴스 IPC로 기존 선택 상태에 전달하며 전송은 사용자의 명시적 클릭 후에만 시작한다.
- **1.2:** 텍스트/클립보드. 파일과 분리된 버전 협상 payload이며 size cap, 수동 수락, 민감정보 경고를 적용한다.
- **1.3:** Windows 11 Explorer `IExplorerCommand`. 설치형만 지원하고 다중 선택, 단일 인스턴스 전달, 제거/업데이트 복구를 검증한다.
- **보류:** macOS/iOS/Android, TURN/클라우드 릴레이, 자동 다운로드, Windows 시작 시 실행. 별도 요구와 보안 설계 없이는 1.x 범위에 넣지 않는다.
