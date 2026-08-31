# PC Bridge 1.0 출시 차단요소 레지스터

최종 갱신: 2026-08-31

이 문서는 로컬 1.0 구현 완료와 실제 판매 출시 완료를 구분한다. 아래 항목이 모두 `PASS`가 되기 전에는 `v1.0.0` 판매 태그나 공식 서명 배포본을 만들지 않는다.

| ID | 차단요소 | 현재 상태 | 담당·필요 권한 | 완료 증거 |
| --- | --- | --- | --- | --- |
| B01 | 최종 MSIX WACK | BLOCKED | 관리자 Windows 세션 | 현재 `PCBridge.msix`보다 새 WACK XML의 `OVERALL_RESULT=PASS`, 필수 FAIL/WARNING 0 |
| B02 | 외부 배포 코드서명 | BLOCKED | 신뢰 코드서명 인증서 소유자 | Portable/Installed EXE와 MSI `Get-AuthenticodeSignature.Status=Valid` |
| B03 | 깨끗한 Windows 설치 행렬 | BLOCKED | Windows 10·11 테스트 장치 | 설치·업데이트·삭제·재설치 결과와 사용자 데이터 보존 기록 |
| B04 | 실제 두 PC 전송 행렬 | BLOCKED | 두 물리 PC와 서로 다른 회선 | 양방향 해시·재연결·거절·취소·단절·디스크 부족 결과표 |
| B05 | Partner Center identity | BLOCKED | Partner Center 계정 소유자 | 예약된 Package Name·Publisher·DisplayName으로 제출 MSIX 생성 |
| B06 | 공개 정책 URL | BLOCKED | HTTPS 게시 권한 | 개인정보·지원·데이터 삭제 URL이 비로그인 상태에서 열림 |
| B07 | Store 상품·인증 | BLOCKED | Partner Center 계정 소유자 | 일회성 가격·시장 설정, 인증 PASS, 필수 거절 사유 0 |

## B01 — 최종 WACK

현재 도구 경로:

`C:\Program Files (x86)\Windows Kits\10\App Certification Kit\appcert.exe`

관리자 PowerShell에서 저장소 루트를 연 뒤 다음 순서로 실행한다.

```powershell
$appcert = 'C:\Program Files (x86)\Windows Kits\10\App Certification Kit\appcert.exe'
$report = Join-Path (Resolve-Path '.\artifacts\v1-evidence\wack').Path 'report.xml'
& $appcert reset
& $appcert test `
  -appxpackagepath (Resolve-Path '.\artifacts\PCBridge.msix') `
  -reportoutputpath $report
& '.\scripts\verify-v1-release.ps1' -RequireWackPass
```

Codex의 비관리자 세션에서는 세 차례 권한 상승을 시도했지만 검사 본체가 시작되지 않았고 최종 보고서도 생성되지 않았다. 기존 `report.xml`은 현재 MSIX보다 약 58분 오래됐으므로 재사용할 수 없다.

Microsoft 공식 절차: <https://learn.microsoft.com/windows/uwp/debug-test-perf/windows-app-certification-kit>

## B02 — 코드서명

인증서 비밀번호는 명령 인수·저장소·일반 파일에 쓰지 않고 현재 프로세스 환경 변수로만 전달한다.

```powershell
$env:PCBRIDGE_SIGNING_PASSWORD = '<인증서 비밀번호>'
.\scripts\publish-release.ps1 `
  -RequireTrustedSignature `
  -CertificatePath 'C:\secure\pcbridge-code-signing.pfx'
Remove-Item Env:\PCBRIDGE_SIGNING_PASSWORD
```

Store 제출 MSIX는 Partner Center 식별자를 사용해 별도로 만들며 Store 서명을 최종 확인한다.

## B03·B04 — 실제 장치 QA

실행 순서와 증거 양식은 `docs/release/PHYSICAL_QA_RUNBOOK.md`를 따른다. 두 PC에는 반드시 같은 해시의 새 빌드를 배포하고 기존 `.pcbridge`와 다운로드 폴더를 삭제하지 않는다.

## B05·B06·B07 — Store 운영

1. Partner Center 계정 유형을 확정한다.
2. 제품명과 identity 세 값을 예약한다.
3. 개인정보 처리방침, 지원, 데이터 삭제 문서를 공개 HTTPS로 게시한다.
4. `-StoreSubmission`과 예약 identity로 MSIX를 다시 만든다.
5. WACK·서명·물리 QA 증거를 첨부하고 일회성 구매로 제출한다.
6. 인증 결과와 거절 사유를 이 레지스터와 `V1_RELEASE_EVIDENCE.md`에 기록한다.
