# PC Bridge Commercial Release Program Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 현재 Windows 기능 개발본을 개인 사용자에게 판매 가능한 Windows 제품으로 전환하고 Microsoft Store에 출시한 뒤, 같은 보안·전송 프로토콜을 사용하는 Mac 클라이언트와 Mac App Store 배포를 순차적으로 제공한다.

**Architecture:** 새 상업 저장소는 기존 .NET 공용 코어와 Windows WPF 클라이언트를 기준선으로 가져오고, Store 패키징과 향후 Mac 클라이언트를 같은 저장소에서 관리한다. 파일은 계속 검증된 직접 WebRTC 경로로만 전송하며 Store·결제·향후 라이선스 계층을 파일 데이터 경로와 분리한다.

**Tech Stack:** .NET 8 이상, C#, WPF, WebView2, PeerJS/WebRTC DataChannel, xUnit, MSIX/Partner Center, 향후 Avalonia 또는 승인된 macOS UI 기술, macOS Keychain, Developer ID/Notarization

**Spec:** `docs/COMMERCIAL_RELEASE_HANDOFF.md`, `docs/COMMERCIAL_SECURITY_BASELINE.md`, `docs/COMMERCIAL_RELEASE_CHECKLIST.md`

## Global Constraints

- 이번 세션에서는 새 저장소, 홈페이지, Store 상품과 Mac 코드를 생성하지 않는다.
- 다음 세션은 사용자가 제공하는 새 저장소에서 시작한다.
- 자체 홈페이지와 통합 결제는 Microsoft Store와 Mac 공개 베타 이후로 보류한다.
- TURN, 파일 중계 서버, 클라우드 업로드와 자동 다운로드를 추가하지 않는다.
- 다운로드 완료 파일은 별도 저장 암호화를 적용하지 않는다.
- 수신 사용자의 명시적 `받기` 전에는 파일 청크를 보내지 않는다.
- 현재 기준 커밋 `d8be07357e33fe0b7a66284ea7e867dad474c426`의 이력과 기존 사용자 데이터를 보존한다.
- 기능 작업은 실패 테스트, 최소 구현, 관련 회귀 테스트, Release 빌드와 검토 가능한 작은 커밋 순서로 수행한다.
- Windows 상업 출시, Microsoft Store, Mac 클라이언트, Mac App Store는 각각 독립 명세와 독립 구현 계획으로 분리한 뒤 실행한다.

---

## 제안 파일 구조

새 상업 저장소를 만들 때 현재 구조를 무리하게 전면 변경하지 않고 다음 책임 경계를 목표로 한다.

- `src/PcBridge.Core/`: 플랫폼 독립 보안·신뢰·전송·버전 계약
- `src/PcBridge.Client/`: 기존 Windows WPF 클라이언트
- `src/PcBridge.Mac/`: Mac UI와 플랫폼 서비스; Mac 단계 전에는 만들지 않음
- `packaging/windows-store/`: MSIX 매니페스트와 Store 전용 자산
- `packaging/macos/`: Mac 서명·공증·Store 설정; Mac 단계 전에는 만들지 않음
- `tests/PcBridge.Core.Tests/`: 공용 프로토콜·보안 회귀
- `tests/PcBridge.Client.Tests/`: Windows UI·서비스·패키징 회귀
- `tests/PcBridge.Mac.Tests/`: Mac 플랫폼 회귀; Mac 단계 전에는 만들지 않음
- `docs/security/`: 위협 모델, SBOM, 출시 보안 기록
- `docs/releases/`: 버전별 검증 결과, 해시와 알려진 제한

## 프로그램 단계

### Task 1: 새 상업 저장소와 재현 가능한 기준선

**Files:**
- Preserve: current repository history through commit `d8be07357e33fe0b7a66284ea7e867dad474c426`
- Create in new repository: `docs/releases/0.9.0-baseline.md`
- Modify in new repository: `README.md`

**Interfaces:**
- Consumes: 사용자가 다음 세션에서 제공하는 새 저장소 URL과 현재 Git 이력
- Produces: 테스트·빌드·해시가 재현된 상업 개발 기준선

- [ ] 새 저장소에 현재 Git 이력을 가져오고 기준 커밋이 동일한지 `git rev-parse HEAD`로 확인한다.
- [ ] `git status --short`가 빈 상태인지 확인한다.
- [ ] 기존 Core·Client·Server 전체 테스트를 실행해 총 266개가 통과하는지 확인한다.
- [ ] 기존 Release 빌드와 포터블 ZIP·MSI를 재생성한다.
- [ ] 기준 산출물의 파일 목록, 버전, SHA-256과 `NotSigned` 상태를 `docs/releases/0.9.0-baseline.md`에 기록한다.
- [ ] 새 저장소 README에 이 빌드가 기능 기준선이며 정식 판매본이 아니라는 점을 기록한다.
- [ ] 기준선 재현만 포함한 첫 커밋을 만들고 서명 태그를 만들지 않는다.

**통과 조건:** 소스 이력, 266개 테스트와 Release 산출물이 현재 저장소와 동일하게 재현된다.

### Task 2: Windows 상업 출시 v1.0 명세 분리

**Files:**
- Create: `docs/superpowers/specs/windows-commercial-v1-design.md`
- Create: `docs/superpowers/plans/windows-commercial-v1.md`
- Reference: `docs/COMMERCIAL_RELEASE_CHECKLIST.md`
- Reference: `docs/COMMERCIAL_SECURITY_BASELINE.md`

**Interfaces:**
- Consumes: Task 1 기준선과 P0 Windows 체크리스트
- Produces: 코드서명, 안정성, 언어, 개인정보와 물리 QA를 포함한 Windows 전용 실행 계획

- [ ] P0 Windows 항목을 기능, 보안, 배포, 운영의 네 영역으로 나눈다.
- [ ] 각 요구사항을 현재 파일과 테스트 위치에 매핑한다.
- [ ] 전송자 속도 표시는 확인된 offset, 수신자 속도는 디스크 기록 offset만 사용하도록 표시 정확도 요구사항을 명세한다.
- [ ] 한국어 하드코딩을 리소스 키로 바꾸고 영어를 추가하는 범위와 오류 코드 계약을 명세한다.
- [ ] 코드서명 키가 없는 환경에서는 공식 산출물 생성이 실패하도록 배포 게이트를 유지한다.
- [ ] 실제 두 물리 PC, 서로 다른 회선, 4GiB 이상 파일, 네트워크 단절과 디스크 부족 시험 절차를 적는다.
- [ ] 범위를 사용자에게 검토받은 뒤 Windows 전용 계획만 실행한다.

**통과 조건:** 구현자가 다른 Store·Mac 범위를 건드리지 않고 Windows 판매 준비만 독립적으로 완료할 수 있다.

### Task 3: Windows v1.0 판매 후보 검증

**Files:**
- Modify according to approved Windows plan: `src/PcBridge.Core/`, `src/PcBridge.Client/`, related tests
- Create: `docs/releases/1.0.0-rc1.md`
- Modify: `docs/COMMERCIAL_RELEASE_CHECKLIST.md`

**Interfaces:**
- Consumes: 승인된 Windows v1.0 명세와 계획
- Produces: 신뢰 서명된 Windows v1.0 RC와 완료된 P0 증거

- [ ] 승인된 계획을 TDD 순서로 실행한다.
- [ ] 전체 자동 테스트와 Release 빌드를 실행한다.
- [ ] 설치형·포터블의 Authenticode가 모두 `Valid`인지 검사한다.
- [ ] 깨끗한 Windows 10/11과 실제 두 PC에서 P0 전송 행렬을 실행한다.
- [ ] 개인정보 처리방침, 이용약관, 지원 이메일과 알려진 제한을 최종 UI·문서와 대조한다.
- [ ] RC 파일 목록, 서명 주체, 커밋, 테스트 수, 물리 QA 결과와 SHA-256을 `docs/releases/1.0.0-rc1.md`에 기록한다.
- [ ] 미완료 P0가 0건일 때만 `v1.0.0` 후보 승인을 요청한다.

**통과 조건:** 알려진 P0/P1 보안 결함이 없고 체크리스트 P0가 전부 증거와 함께 완료된다.

### Task 4: Microsoft Store 배포 명세와 MSIX 출시

**Files:**
- Create: `packaging/windows-store/`
- Create: `docs/superpowers/specs/microsoft-store-release-design.md`
- Create: `docs/superpowers/plans/microsoft-store-release.md`
- Create: `docs/releases/1.0.0-microsoft-store.md`

**Interfaces:**
- Consumes: Task 3의 서명된 Windows v1.0 후보
- Produces: Store 관리형 MSIX, Store 메타데이터와 인증 증거

- [ ] Partner Center 계정 유형과 게시자 표시 이름을 사용자와 확정한다.
- [ ] Microsoft Store 공식 문서를 기준으로 WPF MSIX 패키징 명세를 작성한다.
- [ ] 기존 MSI·포터블 프로필과 Store 프로필의 데이터 소유·마이그레이션 정책을 확정한다.
- [ ] MSIX 설치·업데이트·삭제·재설치 자동화 테스트를 먼저 추가한다.
- [ ] Store 관리형 서명과 업데이트를 사용하는 최소 MSIX 패키징을 구현한다.
- [ ] Windows App Certification Kit와 깨끗한 PC 설치 시험을 통과한다.
- [ ] 한국어·영어 Store 설명, 스크린샷, 개인정보 처리방침과 직접 연결 제한을 등록한다.
- [ ] Store 인증 피드백을 코드·문서·테스트에 반영하고 재검증한다.
- [ ] 승인된 Store 산출물과 외부 판매본의 버전·프로토콜이 같은지 기록한다.

**통과 조건:** Microsoft Store에서 설치·업데이트되는 서명된 제품이 기존 신뢰 데이터와 P2P 기능을 보존한다.

### Task 5: Mac↔Windows 아키텍처 명세

**Files:**
- Create: `docs/superpowers/specs/mac-windows-interoperability-design.md`
- Create: `docs/superpowers/plans/mac-windows-interoperability.md`
- Modify only if approved: platform boundaries under `src/PcBridge.Core/`

**Interfaces:**
- Consumes: 출시된 Windows 프로토콜 v1과 보안 기준
- Produces: Mac UI 기술, WebRTC transport, Keychain, 파일 접근과 상호운용 계약

- [ ] 현재 `PcBridge.Core`의 Windows 의존성을 목록화하고 공용화가 필요한 최소 경계를 정한다.
- [ ] Avalonia, Mac Catalyst와 네이티브 AppKit 중 현재 UI·보안·전송 요구에 맞는 방식을 실제 프로토타입 증거로 비교한다.
- [ ] Mac WebRTC 전송 계층이 기존 채널 결합 지문과 바이너리 청크 계약을 그대로 제공하는지 검증한다.
- [ ] macOS Keychain 장치 키, 장치 식별, Downloads, Finder 선택, 메뉴 막대와 알림 계약을 명세한다.
- [ ] Apple Silicon·Intel 지원 범위와 최소 macOS 버전을 실제 테스트 장비 기준으로 확정한다.
- [ ] Windows와 Mac의 Unicode 파일명 정규화·금지 이름·경로 충돌 정책을 확정한다.
- [ ] 설계를 사용자에게 승인받은 뒤 Mac 구현 계획으로 진행한다.

**통과 조건:** Windows 보안이나 기존 데이터를 약화시키지 않고 Mac이 같은 프로토콜의 독립 구현체가 될 수 있다.

### Task 6: Mac 공개 베타와 상호운용 검증

**Files:**
- Create according to approved design: `src/PcBridge.Mac/`
- Create: `tests/PcBridge.Mac.Tests/`
- Create: `packaging/macos/`
- Create: `docs/releases/mac-beta.md`

**Interfaces:**
- Consumes: Task 5 승인 명세와 Windows 프로토콜 v1
- Produces: Developer ID 서명·공증된 Mac 베타와 Windows↔Mac QA 증거

- [ ] Mac 공용 프로토콜 계약 테스트를 Windows fixture와 공유한다.
- [ ] Mac 플랫폼 서비스를 실패 테스트부터 구현한다.
- [ ] Windows↔Mac 신규 페어링, 기존 신뢰 재연결, 받기·거절과 양방향 전송을 검증한다.
- [ ] 4GiB 이상 파일, 폴더, 다중 대상, 취소, 재실행, 절전과 네트워크 변경을 시험한다.
- [ ] Developer ID 서명, Hardened Runtime과 공증을 자동 검증한다.
- [ ] 최소 두 종류의 Mac 아키텍처 또는 확정된 지원 행렬에서 실제 UI·성능·파일 접근을 검사한다.
- [ ] 공개 베타의 크래시·연결 실패·데이터 손상 결과를 개인정보 없이 집계한다.
- [ ] 데이터 손상 0건과 P0 미수정 0건일 때 Mac App Store 명세로 넘어간다.

**통과 조건:** Windows↔Mac 양방향 상호운용이 실제 장비에서 판매 가능한 수준으로 검증된다.

### Task 7: Mac App Store 배포

**Files:**
- Create: `docs/superpowers/specs/mac-app-store-release-design.md`
- Create: `docs/superpowers/plans/mac-app-store-release.md`
- Modify: `packaging/macos/`
- Create: `docs/releases/mac-app-store.md`

**Interfaces:**
- Consumes: Task 6 Mac 공개 베타와 Apple 배포 계정
- Produces: Sandbox 호환 Mac App Store 빌드와 심사 증거

- [ ] App Sandbox가 네트워크, Downloads와 사용자 선택 폴더 흐름에 미치는 차이를 명세한다.
- [ ] 최소 entitlements와 security-scoped bookmark 실패 테스트를 추가한다.
- [ ] Sandbox 빌드를 구현하고 직접 배포 DMG와 기능 차이를 명시한다.
- [ ] Store 결제 권한과 향후 자체 홈페이지 라이선스를 섞지 않는 정책을 확정한다.
- [ ] 개인정보 라벨, 암호화 수출 응답, 한국어·영어 메타데이터를 실제 동작과 대조한다.
- [ ] App Store 심사 피드백을 반영하고 전체 Windows↔Mac 회귀를 다시 실행한다.
- [ ] 승인된 앱의 버전, 빌드, 프로토콜, 서명과 제한을 Release 기록에 남긴다.

**통과 조건:** Mac App Store 빌드가 Sandbox 안에서도 직접 배포판의 핵심 P2P 보안·수신 승인·무결성 기능을 유지한다.

### Task 8: 자체 홈페이지 프로젝트 시작 게이트

**Files:**
- Future separate specification only after gate: `docs/superpowers/specs/direct-sales-website-design.md`

**Interfaces:**
- Consumes: Microsoft Store 운영 결과와 Mac 공개 베타 또는 App Store 결과
- Produces: 홈페이지·결제·통합 개인 라이선스 프로젝트를 시작할지 여부

- [ ] Microsoft Store 판매·지원 데이터를 통해 실제 수요와 주요 국가를 확인한다.
- [ ] Windows·Mac 한 번 구매와 개인 장치 수 정책을 확정한다.
- [ ] 한국 지급, 해외 세금, 환불과 사기 처리를 담당할 Merchant of Record를 공식 약관으로 비교한다.
- [ ] 라이선스 서비스가 파일 경로와 분리되고 최소 데이터만 처리하는 위협 모델을 승인한다.
- [ ] 코드서명·공증·자동 업데이트 운영 비용과 지원 부담을 산정한다.
- [ ] 사용자가 홈페이지 프로젝트 시작을 명시적으로 승인한 뒤 별도 명세를 작성한다.

**통과 조건:** 판매 데이터와 운영 역량을 근거로 홈페이지 투자를 결정하며, 그전에는 결제·라이선스 코드를 만들지 않는다.

## 프로그램 완료 정의

- Windows v1.0이 Microsoft Store에서 판매·설치·업데이트된다.
- Windows와 Mac이 같은 보안 프로토콜로 양방향 전송된다.
- Mac App Store 또는 공증 DMG의 확정된 배포 경로가 운영된다.
- 모든 배포본의 버전, 프로토콜, 서명, SBOM, 테스트와 SHA-256을 추적할 수 있다.
- 개인정보 처리방침과 실제 데이터 흐름이 일치한다.
- 자체 홈페이지는 별도 승인 전까지 보류 상태를 유지한다.

