# PC Bridge 버전 관리와 출시 절차

최종 갱신: 2026-08-31

## 버전 원칙

- 제품 버전 단일 원본: `Directory.Build.props`의 `PcBridgeVersion`
- 형식: `major.minor.patch`, 현재 `1.0.0`
- 자동 증가는 금지한다. 출시 담당자가 변경 내용을 검토한 뒤 명시적으로 지정한다.
- PATCH: 호환 오류 수정·UI 보정
- MINOR: 기존 연결과 호환되는 새 기능
- MAJOR: 호환되지 않는 제품 또는 신뢰·전송 정책 변화
- P2P 프로토콜 버전은 제품 버전과 별도로 관리하고 인증 단계에서 호환 여부를 검사한다.

Microsoft Store 패키지는 `major.minor.patch.StoreRevision` 네 부분을 사용한다. 첫 제출은 revision 0이다. 같은 소스·제품 버전의 패키지를 제출 절차상 다시 만들 때만 revision을 1씩 올린다. 사용자 기능이 바뀌면 revision으로 숨기지 않고 제품 PATCH 또는 MINOR를 올린다.

## 브랜치와 태그

1. 작업은 `codex/*` 기능 브랜치에서 수행한다.
2. 자동화, 실제 장치와 Store 게이트가 모두 통과한 커밋만 `main`에 병합한다.
3. 최종 커밋에 주석 서명 태그 `v1.0.0`을 만든다.
4. 태그 이후 같은 버전의 소스를 바꾸지 않는다. 수정은 `1.0.1`로 낸다.
5. 배포 산출물, SBOM, SHA-256, WACK 보고서와 테스트 기록을 같은 GitHub Release에 보관한다.

## 한 번의 출시 순서

1. `CHANGELOG.md`와 릴리스 노트를 갱신한다.
2. `scripts/set-release-version.ps1 -Version 1.0.0`으로 버전을 확정한다.
3. Core·Client·Server 전체 Release 테스트와 경고 0 빌드를 수행한다.
4. 한국어·영어 등록·잠금·5개 탭을 실제 렌더링한다.
5. `scripts/publish-release.ps1`로 Portable·MSI·MSIX·CycloneDX SBOM을 만든다.
6. 관리자 권한 WACK를 현재 MSIX에 실행한다.
7. `scripts/verify-v1-release.ps1 -RequireWackPass`로 버전·구조·SBOM·WACK·해시를 검증한다.
8. 외부 배포본은 신뢰 인증서로 서명하고 `-RequireTrustedSignature` 검증을 통과한다.
9. 깨끗한 Windows와 실제 두 회선 PC의 업그레이드·대용량·장애 행렬을 통과한다.
10. Partner Center identity로 MSIX를 다시 만들고 Store 인증을 통과한다.
11. 증거 문서를 갱신한 뒤 병합·태그·Release를 생성한다.

예시:

```powershell
.\scripts\set-release-version.ps1 -Version 1.0.0
dotnet test .\PcBridge.slnx -c Release
dotnet test .\tests\PcBridge.Server.Tests\PcBridge.Server.Tests.csproj -c Release
.\scripts\publish-release.ps1 -Version 1.0.0 -StoreRevision 0
.\scripts\verify-v1-release.ps1 -StoreRevision 0 -RequireWackPass
```

## 긴급 수정과 롤백

- 배포 뒤 P0 보안·데이터 손상 결함이 확인되면 신규 배포를 중지하고 Store 목록을 비공개 또는 제한한다.
- 문제 커밋을 덮어쓰지 않고 수정 브랜치에서 회귀 테스트를 먼저 추가한다.
- 새 `1.0.1`을 전체 게이트로 다시 검증한다.
- Store 패키지는 낮은 버전으로 되돌릴 수 없으므로 이전 소스를 재배포하더라도 더 높은 제품 버전을 사용한다.
- 장치 신뢰·Vault 형식이 바뀌는 수정은 이전 데이터 백업과 전·후방 마이그레이션 실패 처리를 검증한다.

## 1.0 출시 차단 상태

현재 코드·문서·패키지 자동화는 완료됐다. 최종 WACK 관리자 권한 재실행, 신뢰 코드서명, 물리 PC P0 행렬, 공개 정책 URL, Partner Center identity와 인증은 완료 전까지 태그·판매 출시를 차단한다.
