# PC Bridge 1.0.0 출시 증거

최종 갱신: 2026-08-31

이 문서는 “로컬 출시 후보가 완성됨”과 “스토어에서 판매 출시됨”을 구분한다. 재현 가능한 자동 검증만 PASS로 기록하고, 계정·서명·물리 장치가 필요한 항목은 외부 게이트로 남긴다.

## 기준선과 현재 결과

| 항목 | 결과 | 증거 |
| --- | --- | --- |
| 작업 브랜치 | PASS | `codex/v1-store-release` |
| 시작 커밋 | PASS | `e5a4ffc` |
| 제품 버전 | PASS | `Directory.Build.props` = `1.0.0` |
| Core 테스트 | PASS | Release 109/109 |
| Client 테스트 | PASS | Release 190/190 |
| Server 테스트 | PASS | Release 7/7 |
| 전체 테스트 | PASS | Release 306/306 |
| Release 빌드 | PASS | 경고 0, 오류 0 |

## 로컬 구현·검증

| 게이트 | 상태 | 실행 명령 또는 결과 파일 | 비고 |
| --- | --- | --- | --- |
| 제품 버전 1.0.0 일치 | PASS | `scripts/verify-v1-release.ps1` | Portable/MSI/MSIX 검사 |
| 한국어·영어 리소스 | PASS | Client localization tests | 키·자리표시자·ViewModel 동적 문구 |
| UI 렌더 회귀 | PASS | `artifacts/v1-evidence/ui/` | 양 언어 × 등록·잠금·5개 탭 + 설정 하단 = 16장 |
| 전송 경계값 | PASS | Core/Client/실제 PeerJS E2E | 0바이트 왕복, 빈 폴더·재분석 지점·100,000개 초과 목록 처리 |
| 충돌 진단 개인정보 | PASS | CrashDiagnosticWriter/DiagnosticExportService tests | 메시지·PIN·키·전체 경로·내용 제외, 5개·64KiB 제한 |
| 인증·제어 메시지 보안 | PASS | DtlsChannelBinding/P2pSessionCoordinator/P2pTransferCoordinator tests | 채널 바꿔치기·proof 재전송·코드 제한·다른 신뢰 장치의 전송 제어 거절 |
| Portable ZIP | PASS | `artifacts/PCBridge-Portable.zip` | 사용자 데이터·서버 파일 미포함 |
| MSI | PASS | `artifacts/PCBridge-Setup.msi` | 사용자별 설치형 |
| 개발 MSIX | PASS | `artifacts/PCBridge.msix` | 개발 identity, Store 제출용 identity와 구분 |
| 직전 후보 WACK | PASS-STALE | `artifacts/v1-evidence/wack/report.xml` | 19:08 PASS; 최종 MSIX는 19:28 생성 |
| 최종 MSIX WACK | BLOCKED-LOCAL-ELEVATION | 관리자 권한 WACK 재실행 필요 | 세 시도 모두 검사 본체·새 보고서 생성 전 권한 상승에서 중단 |
| 선택 blocked-executable | OPTIONAL-FAIL | 직전 WACK report | 폴더 열기·이메일의 WPF `ShellExecute`; 전체 PASS에 영향 없음 |
| 비밀정보 검사 | PASS | 추적 파일 대상 패턴 검사 | 일치 0건 |
| NuGet 취약점 | PASS | `dotnet list ... --vulnerable` | 알려진 취약 패키지 0건 |
| OSS 고지 | PASS | `docs/legal/OPEN_SOURCE_NOTICES.md` | 배포 의존성 고지 |
| 산출물 해시 | PASS | `artifacts/release-sha256.txt` | 최종 재빌드 때 자동 갱신 |
| 코드서명 | BLOCKED-EXTERNAL | `scripts/verify-v1-release.ps1 -RequireTrustedSignature` | 인증서가 제공되기 전에는 공식 외부 배포 금지 |

WACK의 선택 blocked-executable 항목은 앱이 사용자의 명시적 동작으로 다운로드 폴더 또는 이메일 작성기를 여는 기능과 .NET/WPF 런타임 API를 탐지한 결과다. 숨은 프로그램 실행이나 파일 자동 실행 기능은 없다. 검증 스크립트는 보고서가 현재 MSIX보다 오래되면 실패하도록 고정했다.

## 현재 로컬 후보 SHA-256

| 산출물 | SHA-256 |
| --- | --- |
| `PCBridge-Portable.zip` | `43b01b0c4a792c10e7b1fa40b9c38291a3ab38f0ad69a1f287c2bd53694b94b1` |
| `PCBridge-Setup.msi` | `55dad7bd7bd90b17befe1ec12544eff610ad990496288a3a16a5bf2c5768677d` |
| `PCBridge.msix` | `9e86b7fcabeba1584ef3972775b3d519c07c8cd0b7e9d8ba3281a64ea039fff0` |
| `PCBridge.sbom.cdx.json` | `3292bf25d3f795d0a6101eb1bc6ff32b1dba5dceaa30f88dbeb362471bd92fe9` |

## 실제 UI 증거

- 해상도: 각 PNG 1366×900, 실제 앱 창 1045×849
- 한국어: `setup-ko.png`, `locked-ko.png`, `send-ko.png`, `incoming-ko.png`, `transfers-ko.png`, `history-ko.png`, `settings-ko.png`
- 영어: `setup-en.png`, `locked-en.png`, `send-en.png`, `incoming-en.png`, `transfers-en.png`, `history-en.png`, `settings-en.png`
- 설정 하단: `settings-bottom-ko.png`, `settings-bottom-en.png`
- 확인 범위: 헤더 아이콘, 선택 탭 4면 테두리, 보내기 좌우 그리드, 다중 PC 선택, 빈 상태, 설정 스크롤, 영문 장문과 테마 이름

## 외부 출시 차단

| 게이트 | 상태 | 완료 조건 |
| --- | --- | --- |
| 최종 WACK | BLOCKED-LOCAL-ELEVATION | 관리자 권한으로 현재 `PCBridge.msix` 검사 후 최신 PASS XML 저장 |
| 신뢰 코드서명 | BLOCKED-EXTERNAL | 유효 인증서로 외부 배포 EXE·MSI 서명 및 `Valid` 확인 |
| 물리 PC 업그레이드 | BLOCKED-EXTERNAL | v0.9 Vault·PIN·신뢰·기록 보존 확인 |
| 다른 회선 P2P | BLOCKED-EXTERNAL | 재시작 자동 온라인, 양방향 128MiB/1GiB/4GiB 전송 |
| 장애 행렬 | BLOCKED-EXTERNAL | 거절·취소·디스크 부족·네트워크 단절·복구 |
| Partner Center identity | BLOCKED-EXTERNAL | Name/Publisher/DisplayName 예약 후 제출 MSIX 생성 |
| 공개 정책 URL | BLOCKED-EXTERNAL | 개인정보·지원 문서를 HTTPS URL로 게시 |
| Store 인증 | BLOCKED-EXTERNAL | Partner Center 인증 통과와 필수 거절 사유 0건 |

## 출시 판정

- 로컬 판정: **1.0.0 IMPLEMENTATION COMPLETE / FINAL WACK BLOCKED**
- 판매 판정: **NOT READY FOR SALE**
- 판정 규칙: 외부 출시 차단 항목이 모두 PASS가 되기 전에는 1.0을 “Microsoft Store 판매 출시 완료” 또는 “서명된 공식 배포본”으로 부르지 않는다.
