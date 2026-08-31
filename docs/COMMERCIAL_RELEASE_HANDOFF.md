# PC Bridge 상업 출시 작업 인계서

최종 갱신: 2026-08-31

## 이 문서의 목적

현재 저장소에서 진행하는 1.0 출시 작업과 이후 세션의 외부 출시 단계를 같은 기준으로 이어가기 위한 인계 문서다. 홈페이지·자체 결제와 Mac 코드는 Windows 1.0 출시 안정화 뒤 별도 단계로 유지한다.

## 현재 기준선

- 현재 저장소: `https://github.com/ddoddoeom-bot/pc_brigde`
- 기준 브랜치: `main`
- 1.0 작업 브랜치: `codex/v1-store-release`
- 1.0 시작 기준 커밋: `e5a4ffc`
- 앱 표시 버전: `1.0.0`
- 현재 플랫폼: Windows 10/11 x64
- 배포 형태: 포터블 ZIP, 사용자별 MSI, Microsoft Store용 MSIX
- 현재 상태: 로컬 1.0 구현, 자동 테스트 306개, Release 빌드, 양 언어 실제 UI 렌더, CycloneDX SBOM과 산출물 검증을 통과했다. 개인정보 제외 충돌 로그·진단 ZIP, 데이터 삭제 절차, 심사 재현 메모와 전송 경계값 검증도 완료했다. 직전 MSIX의 WACK는 전체 PASS였지만 최종 패키지는 관리자 권한으로 재실행해야 한다. 신뢰 코드서명, 두 물리 PC의 최종 장시간 전송, Partner Center identity와 Store 인증도 남아 있다.

현재 기준선은 `1.0.0 local release candidate`이며 즉시 유료 판매 가능한 서명·인증 완료본으로 간주하지 않는다.

## 확정된 사업 방향

1. 첫 고객은 개인·가족 사용자다.
2. 구독보다 일회성 개인 라이선스를 우선한다.
3. 첫 상업 채널은 Microsoft Store다.
4. Windows 판매 안정화 후 Mac↔Windows 호환 클라이언트를 개발한다.
5. Mac 버전 안정화 후 Mac App Store를 검토한다.
6. 자체 홈페이지와 통합 결제·라이선스 판매는 후순위 별도 프로젝트로 보류한다.
7. Steam 출시는 현재 범위에서 제외한다.
8. 휴대폰 앱은 Windows·Mac 상용화 이후 별도 검토한다.

## 저장소 원칙

- 현재 저장소와 전체 Git 이력을 Windows 1.0의 단일 기준으로 사용한다.
- 향후 별도 상업 저장소로 옮길 경우 파일 복사가 아니라 전체 이력 이전으로 수행하고, 두 저장소에서 같은 기능을 동시에 수정하지 않는다.
- Store별 패키징 차이는 소스 브랜치가 아니라 `packaging/` 하위 설정으로 분리한다.
- 장기 브랜치는 `main` 하나를 기본으로 하고, 출시본은 `v1.0.0` 형태의 서명 태그로 고정한다.

## 버전 관리 원칙

세 종류의 버전을 분리한다.

1. 제품 버전: 사용자가 보는 `1.0.0` 형식의 Semantic Versioning
2. 빌드 번호: Store 제출과 재빌드를 구분하는 단조 증가 정수
3. P2P 프로토콜 버전: 서로 연결 가능한 보안·전송 규약을 판정하는 독립 정수

Microsoft Store의 네 부분 패키지 버전은 `제품 major.minor.patch.StoreRevision`으로 만든다. 첫 제출은 `StoreRevision=0`, 같은 제품 버전의 패키지만 다시 제출할 때 1씩 올린다. 사용자에게 보이는 기능 변경은 반드시 제품 PATCH 또는 MINOR를 올리고 revision으로 숨기지 않는다.

제품 버전 변경 규칙:

- PATCH: 호환되는 오류 수정과 UI 보정
- MINOR: 호환되는 새 기능과 새 플랫폼 추가
- MAJOR: 기존 장치와 호환되지 않는 신뢰·전송 프로토콜 변경

프로토콜이 바뀌면 앱 버전만 올리지 말고 연결 단계에서 양쪽 호환 여부를 검사해 안전하게 실패해야 한다. 같은 신뢰 데이터를 유지할 수 있는 변경에는 명시적 마이그레이션 테스트가 필요하다.

## 제품 원칙

- 파일은 검증된 WebRTC 직접 연결로만 이동한다.
- TURN, 파일 중계 서버, 클라우드 업로드와 자동 다운로드를 추가하지 않는다.
- 모든 수신은 사용자의 `받기` 또는 `거절` 선택을 거친다.
- 다운로드 완료 파일은 사용자가 바로 열 수 있도록 별도 저장 암호화를 적용하지 않는다.
- 연결 신호 서비스는 파일 본문과 로컬 히스토리를 보관하지 않는다.
- 한 번 등록한 신뢰 PC는 양쪽 앱 재실행 후 초대 코드를 다시 요구하지 않고 자동 재인증한다.
- Store, 결제 또는 향후 라이선스 서버를 사용하더라도 파일 경로와 분리한다.
- 언어는 한국어·영어부터 제공하고 UI 문장을 네트워크 프로토콜에 넣지 않는다.

## 작업 재개 순서

1. 이 문서와 `docs/COMMERCIAL_RELEASE_CHECKLIST.md`를 읽는다.
2. `docs/COMMERCIAL_SECURITY_BASELINE.md`의 P0 보안 게이트를 확인한다.
3. `docs/superpowers/plans/2026-08-31-pc-bridge-v1-store-release.md`의 미완료 단계부터 재개한다.
4. `docs/release/V1_RELEASE_EVIDENCE.md`에서 로컬·물리 PC·Partner Center 차단 상태를 확인한다.
5. 코드 변경 전에 현재 브랜치의 테스트·Release 빌드·산출물 해시를 재현한다.
6. Windows 1.0 상업 출시 게이트부터 완료하고 Mac과 홈페이지 작업을 동시에 시작하지 않는다.

## 관련 문서

- 프로그램 로드맵: `docs/superpowers/plans/2026-08-31-pc-bridge-commercial-release-program.md`
- 판매 준비 체크리스트: `docs/COMMERCIAL_RELEASE_CHECKLIST.md`
- 보안·개인정보 기준: `docs/COMMERCIAL_SECURITY_BASELINE.md`
- 기존 제품 로드맵: `docs/ROADMAP.md`
- 기존 예외 QA: `docs/EXCEPTION_QA_CHECKLIST.md`
- 기존 다음 빌드 목록: `docs/NEXT_BUILD_TODO.md`

