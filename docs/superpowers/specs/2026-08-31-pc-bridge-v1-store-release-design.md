# PC Bridge v1.0 Microsoft Store 출시 설계

작성일: 2026-08-31

## 1. 목적

PC Bridge v0.9의 직접 P2P 전송, 신뢰 장치, 수동 수락, 이어받기, 다중 PC 선택과 로컬 기록을 유지하면서 v1.0을 Microsoft Store에 제출 가능한 Windows 제품으로 만든다. v1.0은 시장 검증을 시작하는 첫 공개판이며, LocalSend의 기능을 한 번에 복제하지 않는다.

## 2. 확정 출시 전략

세 가지 후보 중 `Store 선출시 후 기능 추가`를 채택한다.

1. v1.0에서 Store 배포 기반, 한국어·영어, 일반 사용자용 연결 표현, 상업 출시 문서와 실제 두 PC QA를 완료한다.
2. v1.1에서 Windows 공유 시트 진입을 추가한다.
3. v1.2에서 텍스트·클립보드 전송을 추가한다.
4. v1.3에서 Windows 11 탐색기 `PC Bridge로 보내기` 메뉴를 추가한다.

이 순서는 Store 출시를 네이티브 COM 탐색기 확장이나 P2P 프로토콜 변경에 묶지 않는다.

## 3. v1.0 포함 범위

### 3.1 제품 기능

- 현재 파일·폴더·다중 ZIP 전송 동작을 유지한다.
- 한 번 등록한 신뢰 PC는 양쪽 앱을 다시 실행해 잠금을 풀면 초대 코드 없이 재연결한다.
- 수신자는 항상 `받기` 또는 `거절`을 선택한다.
- TURN, 파일 중계, 클라우드 업로드와 자동 수신은 추가하지 않는다.
- 기존 v0.9 Vault v2, 장치 ID, PIN, 신뢰 PC, 연결 공간과 기록을 그대로 읽는다.
- P2P 보안 프로토콜 버전은 변경하지 않는다.

### 3.2 사용자 화면

- 기본 화면은 `연결된 PC`, `PC 연결하기`, `PC 연결 해제`라는 표현을 사용한다.
- `호스트`, `게스트`, `연결 공간 소유자`는 설정의 `고급 연결 관리`에서만 표시한다.
- 내부 `ConnectionSpace`, `OwnedSpace`, `JoinedSpaces` 모델명과 저장 JSON 필드는 변경하지 않는다.
- 설정에 언어 선택을 추가하고 한국어와 영어를 즉시 전환한다.
- 운영체제 UI 언어가 한국어이면 최초 기본값은 `ko-KR`, 그 외에는 `en-US`다.
- 사용자가 선택한 언어는 장치 프로필에 저장하며 JSON에 필드가 없는 기존 프로필은 위 기본 규칙을 사용한다.
- 성공, 경고, 오류, 온라인과 오프라인 상태는 색상과 텍스트를 함께 사용한다.

### 3.3 배포물

- Store 관리형 MSIX 또는 MSIXUPLOAD
- 기존 사용자용 포터블 ZIP
- Store 외부 설치 검증용 MSI
- 한국어·영어 Store 설명과 기능 목록
- 한국어·영어 각각 최소 4장의 1366×768 이상 PNG 화면
- 300×300 패키지 아이콘과 1:1 Store 로고
- 개인정보 처리방침, 이용약관, 지원 안내, 오픈소스 고지
- Release 산출물 SHA-256 목록과 SBOM

## 4. v1.0 제외 범위

- Windows 공유 시트 수신
- 탐색기 우클릭 메뉴와 `IExplorerCommand`
- 텍스트, 이미지와 클립보드 전송
- Mac, 모바일과 Linux 클라이언트
- TURN과 파일 중계
- 자동 다운로드
- 광고 SDK와 기본 활성 원격 분석
- 자체 결제, 라이선스 서버와 홈페이지 결제
- Windows 시작 시 자동 실행

## 5. 코드 구조

### 5.1 현지화

새 구조는 UI 문장을 네트워크·도메인 코드와 분리한다.

- `src/PcBridge.Client/Localization/ILocalizationService.cs`: 키 기반 문자열 조회와 현재 Culture 변경 계약
- `src/PcBridge.Client/Localization/LocalizationService.cs`: `ko-KR`, `en-US` 리소스 로드와 변경 알림
- `src/PcBridge.Client/Localization/LocExtension.cs`: XAML에서 리소스 키를 사용하는 MarkupExtension
- `src/PcBridge.Client/Resources/Strings.ko-KR.resx`: 한국어 UI 문장
- `src/PcBridge.Client/Resources/Strings.en-US.resx`: 영어 UI 문장
- `src/PcBridge.Client/Presentation/ConnectionCopy.cs`: 내부 연결 상태를 기본·고급 표시 문구로 변환

`LocalizationService`는 인덱서와 `INotifyPropertyChanged`를 제공하고, `LocExtension`은 그 인덱서에 대한 Binding을 반환한다. 언어를 바꾸면 `Item[]` 변경 알림으로 현재 창을 다시 만들지 않고 XAML 문구를 갱신한다. `MainViewModel`과 알림 서비스에는 `ILocalizationService`를 생성자 주입한다.

`MainWindow.xaml`, `MainWindow.xaml.cs`, `MainViewModel.cs`, 알림 서비스와 사용자에게 노출되는 예외 변환은 문자열 리소스 키를 소비한다. 파일명, 장치명과 상대가 보낸 데이터는 포맷 인수로만 전달하며 리소스 키로 사용하지 않는다.

### 5.2 언어 저장

`PortableProfile`에 선택적 `CultureName`을 추가한다. 허용 값은 `ko-KR`, `en-US` 두 개이며 다른 값은 운영체제 기본 규칙으로 정규화한다. 저장은 기존 `ProfilePersistenceQueue`를 사용한다. Vault 형식과 KDF는 변경하지 않는다.

### 5.3 기본 연결 화면과 고급 관리

기본 보내기 화면은 기존 `DeviceSelectionViewModel`과 신뢰 관계를 그대로 사용한다. 기본 화면에서 연결 공간 선택 UI를 새로 만들지 않는다. 한 상대와 여러 연결 공간을 공유하는 경우 기존 `SelectedRelation` 결정 규칙을 유지하며, 사용자가 명시적으로 관계를 바꿔야 하는 충돌만 고급 연결 관리로 안내한다.

설정 화면은 다음 두 영역으로 나눈다.

1. `연결된 PC`: 초대 코드 생성, 코드 입력, 요청 승인, PC 연결 해제
2. `고급 연결 관리`: 소유 공간, 참여 공간, 소유자·참여자와 내부 관계 상세

고급 영역을 접어도 기존 기능과 데이터는 삭제되지 않는다.

### 5.4 배포 모드

`DistributionMode`에 Store 설치형을 구분하는 값을 추가하되 Store와 MSI는 같은 설치형 데이터 루트 `%LOCALAPPDATA%\PCBridge`를 사용한다. MSI와 MSIX는 같은 설치형 단일 인스턴스 키를 사용해 동시에 실행하지 않는다. 포터블은 실행 폴더별 장치 프로필과 단일 인스턴스 키를 유지한다.

Store 삭제 시 `%LOCALAPPDATA%\PCBridge`의 Vault, 기록과 다운로드 파일은 자동 삭제하지 않는다. 설정의 `이 PC 초기화`만 장치 인증정보와 기록을 삭제하며 다운로드 파일은 보존한다.

### 5.5 MSIX 구성

- `installer/PcBridge.StorePackage/`에 패키징 프로젝트와 매니페스트를 둔다.
- Store Identity의 Name, Publisher와 PublisherDisplayName은 Partner Center에서 받은 값으로 빌드 시 주입한다.
- 저장소에는 실제 계정 값 대신 검증 가능한 예제 속성 파일만 둔다.
- 패키지 버전은 제품 버전 `1.0.0`을 `1.0.0.0`으로 변환한다.
- x64 Windows 10/11을 v1.0 지원 대상으로 고정한다.
- `runFullTrust` 외에 필요하지 않은 capability는 선언하지 않는다.
- v1.0 매니페스트에는 Share Target과 탐색기 COM 확장을 등록하지 않는다.

## 6. 버전 관리

### 6.1 단일 원본

`Directory.Build.props`의 `PcBridgeVersion`이 앱, EXE, 문서 표시, MSI 호환 버전과 MSIX 버전의 단일 원본이다.

### 6.2 버전 규칙

- 일반 빌드와 QA 재빌드는 버전을 변경하지 않는다.
- 공식 기능 릴리스만 버전을 변경한다.
- v0.9 다음 공개판은 정확히 `1.0.0`이다.
- 호환 버그 수정은 `1.0.1`, `1.0.2`처럼 Patch를 올린다.
- 사용자 기능 추가는 `1.1.0`, `1.2.0`처럼 Minor를 올린다.
- 신뢰·전송 프로토콜 호환이 깨지는 변경만 Major 후보로 분류하며 제품 버전과 P2P 프로토콜 버전은 별도 관리한다.

### 6.3 릴리스 명령

기존 `increment-release-version.ps1`의 단순 Minor 증가로는 `0.9.0 → 1.0.0`을 표현할 수 없으므로 명시적 목표 버전을 받는 릴리스 흐름으로 교체한다.

- `set-release-version.ps1 -Version 1.0.0`: 형식과 이전 버전보다 큰지 검증한 뒤 단일 원본 갱신
- `publish-release.ps1 -Version 1.0.0`: 버전 갱신, 테스트, 포터블, MSI, MSIX, 해시와 SBOM을 한 릴리스 폴더에 생성
- 같은 버전으로 재실행하면 소스 버전을 다시 증가시키지 않고 산출물을 재생성한다.
- 서명 또는 테스트가 실패하면 `artifacts/releases/1.0.0`을 정식 완료로 표시하지 않는다.

## 7. 개인정보와 법적 문서

### 7.1 개인정보 처리방침

다음 사실을 한국어와 영어로 명시한다.

- 파일 본문과 로컬 기록은 개발자 서버에 업로드하지 않는다.
- PeerJS 신호 서비스는 연결 설정에 필요한 피어 ID, SDP와 ICE 후보를 처리한다.
- 파일은 신뢰된 두 장치의 직접 WebRTC DataChannel로 전송한다.
- 완료된 다운로드 파일은 디스크에서 별도 암호화하지 않는다.
- 오류 로그는 로컬에 저장하며 사용자가 직접 제출할 때만 개발자가 받는다.
- 광고 SDK와 숨은 원격 분석을 포함하지 않는다.

### 7.2 이용약관과 지원

- 개인용 라이선스와 허용 장치 범위를 명시한다.
- 직접 연결이 일부 회사, 학원, 통신사 또는 CGNAT 환경에서 실패할 수 있음을 명시한다.
- 자동 다운로드와 파일 안전성 검사를 제공하지 않음을 명시한다.
- 개발자 이메일 `ddoddoeom@gmail.com`, 재현 정보와 로컬 로그 위치를 제공한다.
- 개인정보·장치 데이터 삭제는 `이 PC 초기화`와 Windows 파일 삭제 방법으로 설명한다.

## 8. QA와 출시 게이트

### 8.1 자동화

- 전체 Core, Client, Server 테스트 통과
- Release 빌드 경고 0, 오류 0
- 한국어·영어 모든 리소스 키 집합 일치
- XAML과 C# 사용자 문구 하드코딩 탐지 테스트
- v0.9 프로필을 v1.0에서 열고 장치 ID·신뢰 관계·기록 유지
- Store/MSI 단일 인스턴스 충돌 방지
- 포터블 프로필 분리 유지
- 패키지 파일 목록에 `.pcbridge`, 다운로드와 테스트 비밀정보 미포함
- 모든 NuGet 패키지 취약점 감사

### 8.2 실제 Windows QA

- Windows 10 x64와 Windows 11 x64 깨끗한 환경
- MSIX 설치·첫 실행·업데이트·삭제·재설치
- 한국어·영어 전환과 재실행 복원
- 100%, 125%, 150%, 175% 배율의 5개 탭
- 키보드만으로 PIN, PC 연결, PC 선택, 파일 선택, 받기·거절
- 한쪽을 늦게 실행하는 자동 재연결 3회
- 같은 LAN과 서로 다른 실제 인터넷에서 A→B, B→A
- 1KB, 128MiB, 1GiB, 4GiB 이상 파일 SHA-256 비교
- 다중 파일·폴더·다중 수신 PC
- 거절 전 파일 바이트 미전송
- 전송 중 네트워크 단절과 이어받기
- 디스크 공간 부족, 읽기 전용 경로, 긴 경로와 예약 이름
- 24시간 유휴 CPU·메모리·재탐색 사용량
- 신규 치명적 로그와 반복 팝업 0건

### 8.3 Store QA

- Windows App Certification Kit 통과
- MSIX 패키지와 설치 파일의 서명 확인
- 한국어·영어 Store 목록 각각 최소 4개 스크린샷
- 직접 P2P 제한과 완료 파일 비암호화를 Store 설명에 공개
- 심사용 두 인스턴스 재현 절차와 테스트 PIN을 제출 메모에 제공
- Store 인증 결과와 거절 사유를 릴리스 기록에 보관

## 9. 누락 검토 결과

현재 저장소에서 v1.0을 막는 누락 항목은 다음과 같다.

1. MSIX 패키징 프로젝트와 Partner Center Identity 주입 경로가 없다.
2. UI 문장이 XAML과 C#에 직접 포함되어 한국어·영어 전환이 불가능하다.
3. `0.9.0 → 1.0.0`을 만드는 명시적 버전 명령이 없다.
4. 개인정보 처리방침, 이용약관과 지원 문서의 공개본이 없다.
5. Store용 한국어·영어 설명과 1366×768 이상 스크린샷 묶음이 없다.
6. Store/MSI 설치형이 동일 데이터 루트를 사용할 때의 단일 인스턴스 정책이 없다.
7. WACK 실행을 릴리스 완료 조건으로 검사하는 스크립트가 없다.
8. 신뢰 코드서명 인증서와 Partner Center 제품 Identity가 현재 작업 폴더에 없다.
9. 실제 학원 PC·노트북의 v0.9→v1.0 이전, 4GiB 전송과 네트워크 단절 시험이 남아 있다.
10. 현재 공개 신호 서비스 의존성과 장애 시 동작을 Store 알려진 제한으로 정리한 문서가 없다.

8번은 외부 계정·인증서 입력이 필요한 출시 권한 항목이다. Store MSIX는 인증 후 Microsoft가 서명하지만, Store 밖에서 배포하는 MSI와 포터블 EXE의 SmartScreen 경고를 제거하려면 별도 신뢰 코드서명이 필요하다.

## 10. 출시 후 시장 검증

- 숨은 원격 분석은 추가하지 않는다.
- Partner Center의 페이지 방문, 획득, 구매, 충돌과 평가 지표를 사용한다.
- Reddit, Threads와 Instagram 게시물은 동일한 짧은 실제 전송 영상과 Store 링크를 사용한다.
- 게시물은 `서로 다른 네트워크의 내 PC`, `클라우드 업로드 없음`, `수동 받기`, `이어받기`를 보여준다.
- 다운로드 수와 별도로 지원 메일의 연결 실패 유형, 환불 사유와 반복 사용 후기를 익명 집계한다.
- 30일 결과로 v1.1 Windows 공유 시트의 우선순위를 재확인하되 이미 확정한 직접 연결·수동 수락 원칙은 바꾸지 않는다.

## 11. 후속 로드맵

### v1.1 Windows 공유 시트

MSIX Share Target, App Lifecycle 활성화, 실행 중 인스턴스 전달과 `SendDraftService`를 추가한다. 사용자가 받을 PC를 선택하기 전에는 전송하지 않는다.

### v1.2 텍스트·클립보드

파일 임시 변환이 아닌 명시적 `TransferContentKind`를 도입한다. 클립보드 자동 감시는 하지 않고 버튼을 누른 시점의 일반 텍스트만 사용한다. 수신자는 받기·거절 후 `클립보드에 복사`를 선택한다.

### v1.3 탐색기 메뉴

패키지 ID와 네이티브 `IExplorerCommand` COM DLL을 사용해 Windows 11 현대식 메뉴에 등록한다. 탐색기 UI 경로에서는 파일 스캔과 압축을 수행하지 않고 선택 경로를 실행 중 앱에 전달한 뒤 반환한다.

### 이후

Windows Store 운영 결과와 실제 구매·반복 사용이 확인된 뒤 Windows↔Mac 공개 베타를 별도 저장소와 설계로 진행한다.

## 12. 완료 정의

v1.0 완료는 다음을 모두 만족한 상태다.

- 제품 버전 `1.0.0`과 P2P 프로토콜 호환 정책이 문서·바이너리·패키지에서 일치한다.
- v0.9 사용자 데이터가 유지된다.
- 한국어·영어 UI와 Store 자료가 준비된다.
- 포터블 ZIP, MSI와 Store MSIX 산출물이 동일 소스 커밋에서 재현된다.
- 자동화, WACK와 실제 두 PC P0 시험이 통과한다.
- 개인정보 처리방침, 이용약관, 지원·제한 문서가 실제 동작과 일치한다.
- 알려진 P0/P1 보안 결함이 0건이다.
- Partner Center Identity를 적용한 패키지가 인증 제출 가능한 상태다.

## 13. Microsoft 공식 참고

- Store 시작과 MSIX 장점: <https://learn.microsoft.com/en-us/windows/apps/publish/get-started>
- Win32·WPF Store 배포: <https://learn.microsoft.com/en-us/windows/apps/distribute-through-store/how-to-distribute-your-win32-app-through-microsoft-store>
- MSIX 패키지 요구사항: <https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/app-package-requirements>
- Store 목록과 언어별 자료: <https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/add-and-edit-store-listing-info>
- Store 스크린샷 요구사항: <https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/screenshots-and-images>
- Windows 공유 대상: <https://learn.microsoft.com/en-us/windows/apps/develop/windows-integration/integrate-sharesheet-receive>
- Windows 11 탐색기 메뉴: <https://learn.microsoft.com/en-us/windows/apps/desktop/modernize/integrate-packaged-app-with-file-explorer>
