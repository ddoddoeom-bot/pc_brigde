# PC Bridge

집·학원·가족 PC처럼 내가 관리하는 Windows 장치끼리 파일을 직접 보내는 앱입니다. USB용 포터블 ZIP, 사용자별 Windows MSI 설치형, Microsoft Store용 MSIX를 제공하며 양쪽에서 같은 버전의 PC Bridge가 실행 중일 때 동작합니다. UI는 한국어와 영어를 지원합니다.

## 핵심 구조

- 프로그램은 한 종류뿐입니다. 호스트용·게스트용 실행 파일을 따로 만들지 않습니다.
- 각 Windows PC는 고유한 장치 신원과 숫자 8자리 잠금 PIN을 따로 가집니다.
- 각 PC는 `내 연결 공간` 하나를 만들 수 있고, 동시에 다른 PC가 만든 여러 연결 공간에 참여할 수 있습니다.
- 호스트·게스트는 PC 전체 역할이나 전송 권한 등급이 아닙니다. 특정 연결 공간을 누가 만들었는지만 뜻합니다.
- 예를 들어 노트북과 와이프 PC가 각자 공간을 만들고, 학원 PC는 같은 장치 신원으로 두 공간에 모두 참여할 수 있습니다.
- 파일 요청은 선택한 PC에만 각각 전달됩니다. 두 PC를 선택하면 두 요청이 독립적으로 생성되어 한쪽은 `받기`, 다른 쪽은 `거절`할 수 있습니다.

## 전송 방식

- 파일은 WebRTC 데이터 채널을 통해 송신 PC에서 수신 PC로 직접 이동합니다.
- PeerJS 공개 신호 서비스는 두 PC가 서로 찾도록 연결 정보만 교환합니다. 파일명, 파일 내용, 히스토리를 저장하거나 중계하지 않습니다.
- STUN으로 직접 연결 경로를 찾으며 TURN·파일 서버·클라우드 저장소로 우회하지 않습니다. 선택된 경로가 `relay`이면 앱이 연결을 거절합니다.
- 회사·학원·통신사 네트워크가 직접 연결을 막으면 `직접 연결 불가`로 표시되고 전송되지 않습니다. 이 앱에는 중계 전송 대안이 없습니다.
- WebRTC 연결 자체는 표준 DTLS로 보호됩니다. 다운로드 폴더의 실제 파일은 별도 암호화하지 않아 Windows 탐색기에서 그대로 열 수 있습니다.

## 처음 실행하고 연결하기

1. 포터블 폴더의 `PCBridge.exe`를 실행하거나 `PCBridge-Setup.msi`로 설치한 PC Bridge를 실행합니다.
2. 각 PC에서 `이 PC 이름`과 숫자 8자리 PIN을 따로 설정해 `이 PC 등록`을 완료합니다.
3. 초대할 PC에서 `내 연결 공간` 이름을 정하고 한 번 생성합니다.
4. 해당 PC에서 `게스트 초대 코드 만들기`를 누릅니다. 숫자 8자리 코드는 10분 동안 유효합니다.
5. 참여할 PC에서 코드를 입력하고 `연결 공간 참여`를 누릅니다.
6. 호스트 화면에 표시된 상대 장치 이름, 실제 Windows PC 이름, 4자리 확인번호를 확인합니다.
7. 호스트가 `선택한 요청 승인`을 누르면 두 PC의 신뢰 관계가 해당 연결 공간에 묶여 저장됩니다.

다른 호스트 공간에도 참여하려면 그 호스트에서 새 코드를 받아 같은 과정을 반복합니다. 이미 참여한 공간이나 다른 PC의 연결은 그대로 유지됩니다. 연결 공간에서 `나가기` 또는 `참여 해제`를 해도 다른 공간 관계와 과거 히스토리는 삭제되지 않습니다.

8자리 코드는 일회용 연결 정보일 뿐입니다. 코드가 맞더라도 호스트의 최종 승인 전에는 신뢰 PC로 등록되지 않습니다.

## 파일 보내고 받기

1. 온라인으로 표시된 받을 PC를 하나 이상 선택하고, 해당 PC와 공유하는 연결 공간을 고릅니다. 집–학원만 선택하면 와이프 PC에는 요청이 가지 않습니다.
2. 파일 또는 폴더를 선택해 보냅니다. 여러 파일이나 폴더는 ZIP 한 개로 준비됩니다.
   폴더를 압축하는 동안 `보낼 항목 확인 → ZIP 압축 → 무결성 확인` 단계와 현재 파일, 처리 용량, 완료 파일 수, 퍼센트가 보내기 화면에 표시됩니다.
3. 받는 PC에는 보낸 PC, 연결 공간, 파일명, 크기와 함께 요청이 표시되고 알림음이 납니다.
4. 받는 사람이 `받기`를 누르기 전에는 파일 데이터가 전송되지 않습니다. `거절`하면 전송이 시작되지 않습니다.
5. 수락하면 보내는 쪽에도 알림음이 나고, 양쪽에 진행률·속도·예상시간이 표시됩니다.
6. 포터블 완료 파일은 실행 파일 옆 `다운로드`에, 설치형 완료 파일은 Windows `다운로드\PCBridge`에 저장됩니다. 같은 이름이 있으면 기존 파일을 덮어쓰지 않고 `(1)`, `(2)`를 붙입니다.

0바이트 파일도 정상 전송합니다. 비어 있는 폴더는 전송 요청을 만들지 않고 사용자에게 다시 선택하도록 안내합니다. 한 요청의 파일 목록은 최대 100,000개이며, 폴더 안의 심볼릭 링크·재분석 지점은 다른 위치의 파일이 의도치 않게 포함되지 않도록 건너뜁니다. 받은 ZIP은 자동으로 압축 해제하지 않습니다.

전송이 끊기면 받은 임시 조각을 남겨 이어받기에 사용합니다. 원본 파일이 이동·삭제됐거나 상대 PC의 신뢰 키가 바뀌면 이어받을 수 없습니다.

## 권한, 알림과 히스토리

- `수신 전용`을 켜면 해당 PC에서 업로드·보내기가 차단되고 받기·거절만 할 수 있습니다.
- 자동 다운로드는 없습니다. 모든 요청은 사용자가 `받기` 또는 `거절`해야 합니다.
- 요청 도착, 상대방 수락, 완료 또는 오류 때 알림음이 납니다. 설정에서 끌 수 있습니다.
- 히스토리는 서버나 다른 PC에서 가져오지 않고 현재 Windows PC의 로컬 프로필에 기록됩니다.
- 집–학원 전송 기록이 와이프 PC에 자동으로 보이지 않으며, 같은 실행 파일을 써도 PC별 기록은 분리됩니다.
- `전체 기록 삭제`는 현재 PC의 기록만 지웁니다. 이미 받은 파일, 다른 PC의 기록과 신뢰 관계는 유지됩니다.
- 전송 기록은 파일명·크기·SHA-256·상대 PC·연결 공간·시간·완료 상태를 남기는 확인용 기록이며 법적 전자서명은 아닙니다.
- 설정의 `테마 컬러`에서 10개 색 중 하나를 누르면 즉시 적용되고 현재 PC 프로필에 저장됩니다.
- 포터블과 설치형 모두 최소화하면 작업표시줄에서 사라지고 시스템 트레이에서 계속 실행됩니다. 트레이 아이콘을 두 번 누르면 창이 복원됩니다.
- 같은 배포 폴더의 앱을 다시 실행하면 두 번째 프로세스를 만들지 않고 기존 트레이 창을 복원합니다. 같은 장치 키가 동시에 두 번 접속하는 문제를 막습니다.
- 오류 제보가 필요하면 설정의 `진단 자료 내보내기`를 사용합니다. ZIP에는 앱·시스템 버전과 오류 메시지를 제외한 제한된 충돌 진단만 포함되며 PIN, 개인키, 파일 내용과 전체 파일 경로는 넣지 않습니다.

## 포터블 폴더와 PC별 데이터

앱은 `PCBridge.exe`가 있는 위치를 기준으로 파일을 관리합니다.

- `다운로드/`: 모든 PC가 볼 수 있는 검증 완료 실제 파일. 평문으로 저장됩니다.
- `.pcbridge/hosts/<HostKey>/secure.dat`: 해당 Windows PC의 PIN 보호 장치 신원, 개인키, 연결 공간과 신뢰 목록.
- `.pcbridge/hosts/<HostKey>/secure.dat.hostkey`: Windows DPAPI로 보호한 해당 PC·사용자 전용 보조키. 다른 PC로 복사해도 열 수 없습니다.
- `.pcbridge/hosts/<HostKey>/history.json`: 해당 Windows PC의 로컬 전송 기록.
- `.pcbridge/hosts/<HostKey>/temp/`: 해당 Windows PC의 전송 준비 ZIP과 이어받기 임시 파일.
- `.pcbridge/hosts/<HostKey>/webview/`: 해당 Windows PC의 숨겨진 P2P 엔진 데이터.

같은 USB를 다른 PC에서 실행해도 장치 신원과 PIN은 그 PC 전용으로 새로 만들어집니다. 따라서 집·와이프·학원 PC가 같은 USB나 복사된 프로그램을 사용해도 서로의 장치 키와 히스토리를 덮어쓰지 않습니다. 다운로드 폴더만 실행 파일 위치를 기준으로 함께 사용할 수 있습니다.

PIN을 잊으면 `이 PC 초기화` 후 해당 PC를 다시 등록해야 합니다. 초기화해도 `다운로드`의 실제 파일은 유지됩니다.

FAT32는 4GB가 넘는 단일 파일을 저장하지 못합니다. 큰 파일에는 exFAT 또는 NTFS USB를 사용하세요.

## Windows 설치형

- `PCBridge-Setup.msi`는 현재 Windows 사용자 영역의 `%LOCALAPPDATA%\Programs\PCBridge`에 설치됩니다.
- 최초 실행 시 포터블과 별개의 장치 이름과 숫자 8자리 PIN을 새로 설정합니다. 포터블의 장치 ID·신뢰 관계·PIN을 자동 복사하지 않습니다.
- 설치형 인증정보와 기록은 `%LOCALAPPDATA%\PCBridge\.pcbridge\hosts\<HostKey>`에 저장됩니다.
- 포터블과 동일하게 최소화하면 작업표시줄에서 사라지고 시스템 트레이로 이동합니다. 트레이 아이콘을 두 번 누르거나 `PC Bridge 열기`를 선택하면 복원됩니다.
- 창의 X 또는 트레이의 `종료`는 프로그램을 완전히 종료합니다.
- 제거해도 사용자의 인증정보와 다운로드 파일은 자동 삭제하지 않습니다.
- Windows 시작 시 자동 실행은 아직 제공하지 않습니다.

## 기존 버전에서 갱신할 때

새 `PCBridge.exe`, `P2pAssets\PEERJS-LICENSE.txt`, `사용설명서.md`만 기존 포터블 폴더에 덮어씁니다. P2P 실행 엔진은 변조 방지를 위해 EXE 안에 내장되므로 예전 `P2pAssets\engine.html`과 `peerjs.min.js`는 더 이상 사용하지 않습니다. `.pcbridge`와 `다운로드`는 삭제하지 마세요.

처음 PIN을 정상 입력하면 기존 Vault v1은 같은 장치 ID와 신뢰 관계를 유지한 채 DPAPI 보조키를 쓰는 Vault v2로 자동 전환됩니다. 전환 전 원본은 같은 폴더의 `secure.dat.pre-v2.bak`에 한 번만 보관됩니다.

예전 루트 `.pcbridge/secure.dat`가 있으면 최초로 PIN을 올바르게 입력한 Windows PC가 그 프로필을 한 번 가져옵니다. 원본은 백업한 뒤 그 PC의 `.pcbridge/hosts/<HostKey>/`로 옮겨지며, 다른 PC가 같은 프로필을 복제해 장치 충돌을 만들 수 없도록 소유 정보가 기록됩니다. 이후 다른 PC는 `이 PC 등록`으로 별도 장치를 만듭니다.

이전 중계 서버용 파일이나 데이터가 남아 있어도 새 버전은 사용하지 않습니다.

## 실행 조건과 문제 해결

- Windows 10/11 x64
- Microsoft Edge WebView2 Runtime
- 인터넷 연결과 양쪽 앱 실행

`P2P: 오류` 또는 WebView2 Runtime 안내가 나오면 Windows 업데이트나 Microsoft Edge WebView2 Runtime 설치 상태를 확인하세요. `직접 연결 불가`는 신호 서비스 접속에는 성공했지만 현재 두 네트워크 사이에서 직접 ICE 경로를 만들지 못했다는 뜻입니다. 두 앱을 다시 실행하거나 다른 네트워크에서 시도하세요.

한 번 연결 승인을 마친 PC는 암호화된 로컬 보관소에 신뢰 관계를 저장합니다. 양쪽 앱을 다시 실행하고 각자의 8자리 PIN으로 잠금을 풀면 별도의 연결 코드 없이 적은 메모리로 시간차 재탐색을 계속하며, 다시 온라인이 된 뒤 양방향 수동 승인 전송을 사용할 수 있습니다. 이미 온라인인 PC에서 `새로고침`을 눌러도 중복 연결을 만들지 않습니다.

v0.8부터 온라인 판정과 최초 페어링은 실제 WebRTC DTLS 인증서 지문, 양쪽 PC가 연결마다 새로 만든 난수, 저장된 ECDSA 장치 공개키를 하나의 서명 원문으로 결합합니다. 신호 서버가 연결 정보를 바꾸거나 과거 인증 메시지를 다시 보내도 다른 DTLS 채널에서는 인증되지 않습니다. 보안 프로토콜 v3로 변경되었으므로 v0.7과 v0.8을 섞어 사용하지 말고 양쪽 PC를 모두 v0.8 이상으로 교체해야 합니다. 기존 PIN·장치 키·신뢰 PC·연결 공간·기록은 그대로 유지됩니다.

백신이나 SmartScreen은 코드 서명이 없는 개인용 실행 파일을 경고할 수 있습니다. 공식 배포에는 신뢰된 RSA 코드 서명 인증서와 타임스탬프를 적용해야 하며, 서명하지 않은 로컬 개발 빌드는 출처와 SHA-256을 직접 확인하세요. `-RequireTrustedSignature`를 사용하면 인증서가 없을 때 버전 증가나 게시가 시작되기 전에 실패합니다.

## 개발자용 빌드

.NET 8 SDK가 설치된 Windows x64 환경에서 실행합니다.

```powershell
dotnet test .\PcBridge.slnx -c Release
.\scripts\publish-portable.ps1
.\scripts\publish-installer.ps1
.\scripts\publish-store.ps1
```

완성물은 `artifacts/PCBridge-Portable`, `artifacts/PCBridge-Portable.zip`, `artifacts/PCBridge-Installed`, `artifacts/PCBridge-Setup.msi`, `artifacts/PCBridge.msix`, `artifacts/PCBridge.sbom.cdx.json`으로 생성됩니다. 포터블 게시 스크립트는 기존 폴더의 `.pcbridge`와 `다운로드`를 보존합니다. ZIP·MSI·MSIX에는 인증정보·기존 다운로드·중계 또는 서버 실행 파일을 넣지 않습니다.

현재 제품 버전의 단일 원본은 `Directory.Build.props`이며 1.0 출시 후보는 `1.0.0`입니다. 버전은 빌드할 때 자동으로 오르지 않습니다. 먼저 새 버전을 명시적으로 정한 뒤 Portable·MSI·MSIX를 같은 버전으로 생성합니다.

```powershell
.\scripts\publish-release.ps1 -Version 1.0.0
```

다음 패치 릴리스는 `1.0.1`, 기능 릴리스는 `1.1.0`처럼 지정합니다. 현재 버전만 유지해 다시 만들 때는 `-Version`을 생략합니다. Microsoft Store 제출본은 Partner Center에서 예약한 값을 직접 주입해야 하며 개발용 기본 identity로는 제출 모드가 시작되지 않습니다.

```powershell
.\scripts\publish-release.ps1 -Version 1.0.0 -StoreSubmission `
  -PackageName '<Partner Center Package/Identity/Name>' `
  -Publisher '<Partner Center Publisher>' `
  -PublisherDisplayName '<Partner Center display name>' `
  -StoreRevision 0
```

제품 버전은 `1.0.0`처럼 사용자가 보는 SemVer이고, `StoreRevision`은 같은 제품 버전을 Store에 다시 제출할 때만 `0`, `1`, `2` 순서로 올리는 4번째 MSIX 번호입니다. 기능이나 수정 내용이 바뀌면 `StoreRevision`만 올리지 말고 제품 버전을 `1.0.1` 또는 `1.1.0`으로 바꿉니다.

신뢰된 PFX 코드 서명 인증서가 준비된 공식 배포는 비밀번호를 파일이나 명령 인수에 적지 않고 환경 변수로 전달합니다. EXE를 먼저 서명하고 MSI 생성 후 MSI도 서명하며, 신뢰 체인 검증이 실패하면 배포가 중단됩니다.

```powershell
$env:PCBRIDGE_SIGNING_PASSWORD = '<PFX 비밀번호>'
.\scripts\publish-release.ps1 -RequireTrustedSignature -CertificatePath 'C:\secure\pcbridge-code-signing.pfx'
Remove-Item Env:\PCBRIDGE_SIGNING_PASSWORD
```

신뢰 인증서가 아직 없는 내부 기능 QA 빌드는 `publish-release.ps1`에서 `-RequireTrustedSignature`를 빼고 만들 수 있지만, 이 산출물은 `NotSigned`이며 SmartScreen 경고를 해결한 공식 외부 배포본이 아닙니다. 자체서명 인증서는 서명 파이프라인 자동 테스트에서만 사용합니다. Store 제출 전에는 `scripts/verify-v1-release.ps1 -RequireWackPass`로 제품 버전, ZIP/MSIX 구조, CycloneDX SBOM, SHA-256과 WACK 결과를 확인하고 `docs/release/V1_RELEASE_EVIDENCE.md`의 외부 게이트도 모두 확인합니다.

### 남은 실제 장치 검증

자동화와 로컬 빌드 검증은 통과했지만 실제 A/B 두 PC에서 다음 항목은 다시 확인해야 합니다.

- 두 대 이상 PC 카드 선택과 전체 선택·전체 해제
- 각 PC의 독립적인 받기·거절
- 128MiB 이상 전송과 진행률·속도·예상시간
- 설치형 최소화·트레이 복원과 실제 제거

상세 게이트는 `docs/ROADMAP.md`, `docs/NEXT_BUILD_TODO.md`, `design-qa.md`에 기록합니다.
