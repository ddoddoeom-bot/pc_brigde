# PC Bridge 1.0.0 출시 증거

최종 갱신: 2026-08-31

이 문서는 “코드가 작성됨”과 “판매 가능한 출시가 검증됨”을 구분한다. 결과 파일이 없거나 외부 검증이 끝나지 않은 항목은 통과로 표시하지 않는다.

## 기준선

| 항목 | 결과 | 증거 |
| --- | --- | --- |
| 시작 브랜치 | PASS | `codex/v1-store-release` |
| 시작 커밋 | PASS | `e5a4ffc` |
| Core 테스트 | PASS | Release 101/101, 2026-08-31 |
| Client 테스트 | PASS | Release 158/158, 2026-08-31 |
| Server 테스트 | PASS | Release 7/7, 2026-08-31 |

## 로컬 구현·검증

| 게이트 | 상태 | 실행 명령 또는 결과 파일 | 비고 |
| --- | --- | --- | --- |
| 제품 버전 1.0.0 일치 | PENDING | `scripts/verify-v1-release.ps1` | Portable/MSI/MSIX |
| 전체 자동 테스트 | PENDING | `dotnet test PcBridge.slnx -c Release` | Server 별도 포함 |
| 한국어·영어 리소스 일치 | PENDING | Client localization tests | 키·자리표시자 |
| UI 렌더 회귀 | PENDING | `artifacts/v1-evidence/ui/` | ko/en, 탭·스크롤·contrast |
| Portable ZIP | PENDING | `artifacts/PCBridge-Portable.zip` | SHA-256 포함 |
| MSI | PENDING | `artifacts/PCBridge-Setup.msi` | SHA-256 포함 |
| 개발 MSIX | PENDING | `artifacts/PCBridge.msix` | 제출용 identity와 구분 |
| WACK | PENDING | `artifacts/v1-evidence/wack/` | 실패 0건 필요 |
| 비밀정보·취약점·OSS | PENDING | release verification output | 알려진 P0/P1 0건 |

## 외부 출시 차단

| 게이트 | 상태 | 완료 조건 |
| --- | --- | --- |
| 신뢰 코드서명 | BLOCKED-EXTERNAL | 유효 인증서로 MSI/Portable 서명 및 `Valid` 확인 |
| 물리 PC 업그레이드 | BLOCKED-EXTERNAL | v0.9 Vault·PIN·신뢰·기록 보존 확인 |
| 다른 회선 P2P | BLOCKED-EXTERNAL | 재시작 자동 온라인, 양방향 128MiB/1GiB/4GiB 전송 |
| 장애 행렬 | BLOCKED-EXTERNAL | 거절·취소·디스크 부족·네트워크 단절·복구 |
| Partner Center identity | BLOCKED-EXTERNAL | Name/Publisher/DisplayName 예약 |
| 공개 정책 URL | BLOCKED-EXTERNAL | 개인정보·지원 문서를 HTTPS URL로 게시 |
| Store 인증 | BLOCKED-EXTERNAL | Partner Center 인증 통과와 거절 사유 0건 |

## 출시 판정

- 현재 판정: **NOT READY FOR SALE**
- 판정 규칙: 위 `PENDING`과 `BLOCKED-EXTERNAL`이 모두 `PASS`가 되기 전에는 1.0을 “판매 출시 완료”로 부르지 않는다.
