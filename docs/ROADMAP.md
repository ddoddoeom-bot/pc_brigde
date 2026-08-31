# PC Bridge 로드맵

최종 갱신: 2026-08-31

## 현재 상태

**v1.0.0 로컬 출시 후보 구현·자동 검증 완료 — 외부 출시 게이트 대기**

시안 1의 카드 전체 다중 선택, 전체 선택·전체 해제, 명시적 선택 요약과 P2P 전용 규칙을 유지한다. v0.8의 채널 결합 인증과 v0.9의 온라인 복구 상태 정리를 1.0의 호환 기준선으로 삼는다. 기존 Vault·PIN·신뢰 PC·연결 공간·기록과 전송 프로토콜은 바꾸지 않는다. 1.0은 명시적 버전 관리, 한국어·영어 UI, 일반 사용자의 연결 용어 단순화, Microsoft Store MSIX, 법무·지원·목록 자료와 출시 증거를 추가한다. 신뢰 코드서명, WACK, 두 물리 PC의 장시간 전송·네트워크 단절과 Partner Center 인증은 통과 전까지 출시 차단으로 유지한다.

상세 실행 문서:

- 명세: `docs/superpowers/specs/2026-08-24-pc-bridge-stabilization-ux-design.md`
- 구현 계획: `docs/superpowers/plans/2026-08-24-pc-bridge-stabilization-ux.md`
- v0.3 명세: `docs/superpowers/specs/2026-08-28-pc-bridge-lifecycle-reconnect-version-design.md`
- v0.3 구현 계획: `docs/superpowers/plans/2026-08-28-pc-bridge-lifecycle-reconnect-version.md`
- v0.5 보안 명세: `docs/superpowers/specs/2026-08-28-pc-bridge-security-hardening-design.md`
- v0.5 구현 계획: `docs/superpowers/plans/2026-08-28-pc-bridge-security-hardening.md`
- v0.8 채널 결합 명세: `docs/superpowers/specs/2026-08-31-pc-bridge-channel-bound-security-design.md`
- v0.8 구현 계획: `docs/superpowers/plans/2026-08-31-pc-bridge-channel-bound-security.md`
- 다음 작업 체크리스트: `docs/NEXT_BUILD_TODO.md`
- 현재 깨끗한 후보: `artifacts/.staging-command-refresh-final-20260825/PCBridge-Portable.zip`
- 현재 표준 배포본: `artifacts/PCBridge-Portable.zip`
- 상업 출시 인계: `docs/COMMERCIAL_RELEASE_HANDOFF.md`
- 상업 출시 체크리스트: `docs/COMMERCIAL_RELEASE_CHECKLIST.md`
- 상업 보안 기준: `docs/COMMERCIAL_SECURITY_BASELINE.md`
- Microsoft Store → Mac App Store 프로그램: `docs/superpowers/plans/2026-08-31-pc-bridge-commercial-release-program.md`
- v1.0 Store 명세: `docs/superpowers/specs/2026-08-31-pc-bridge-v1-store-release-design.md`
- v1.0 실행 계획: `docs/superpowers/plans/2026-08-31-pc-bridge-v1-store-release.md`
- v1.0 출시 증거: `docs/release/V1_RELEASE_EVIDENCE.md`
- 버전 관리와 출시 절차: `docs/release/VERSIONING_AND_RELEASE_PROCESS.md`
- 출시 차단요소 레지스터: `docs/release/RELEASE_BLOCKER_REGISTER.md`
- 실제 두 PC QA 실행표: `docs/release/PHYSICAL_QA_RUNBOOK.md`

## 상업 출시 방향 — 현재 저장소에서 진행

- [x] 현재 저장소의 `codex/v1-store-release` 격리 브랜치에서 1.0 작업을 시작한다.
- [x] 변경 전 Core 101 + Client 158 + Server 7 = 266개 기준 테스트를 통과한다.
- [ ] Windows 판매 준비와 신뢰 코드서명·물리 PC P0 QA를 완료한다.
- [ ] Microsoft Store용 MSIX를 첫 상업 판매 채널로 출시한다.
- [ ] Windows 출시 안정화 뒤 Mac↔Windows 공용 프로토콜 클라이언트를 개발한다.
- [ ] 공증 DMG 공개 베타 후 Mac App Store Sandbox 빌드를 검토한다.
- [ ] 자체 홈페이지·통합 결제·라이선스는 Store 운영과 Mac 베타 이후 별도 프로젝트로 보류한다.
- [ ] Steam과 휴대폰 앱은 현재 상업 출시 범위에 포함하지 않는다.

1.0 로컬 구현은 현재 저장소에서 진행한다. Partner Center 계정·제품명 예약·제출, 신뢰 코드서명 인증서와 물리 PC 검증은 외부 준비가 필요한 출시 게이트다. Mac, 자체 결제와 홈페이지 판매 구현은 Windows 1.0 안정화 전에는 시작하지 않는다.

## 8단계 — v1.0.0 Microsoft Store 출시 후보

### 로컬 구현

- [x] 제품 버전을 명시적 `1.0.0` 단일 원본으로 전환
- [x] 한국어·영어 런타임 전환과 기존 프로필 호환 저장
- [x] 일반 UI의 호스트·게스트·연결 공간 용어를 `연결된 PC` 중심으로 단순화
- [x] Portable·MSI·MSIX가 같은 제품 버전으로 재현 가능하게 빌드
- [x] MSIX full-trust 패키지와 Store 제출용 식별자 검증
- [x] 개인정보처리방침·이용약관·OSS·지원·Store 목록 원고 작성
- [x] 개인정보 제외 충돌 로그·진단 ZIP, 데이터 삭제 절차와 Store 심사 재현 메모 작성
- [x] 0바이트 파일, 빈 폴더, 재분석 지점과 100,000개 초과 파일 목록 경계 처리
- [x] 실제 UI 스크린샷과 Store asset 규격 검증
- [ ] 최종 MSIX WACK 재검사; 직전 후보 전체 PASS, 최종 실행은 관리자 권한 상승 취소로 차단
- [x] 전체 자동 테스트, UI 렌더, 보안·비밀정보·SBOM·해시 검증

로컬 검증은 306개 자동 테스트, 경고 0 Release 빌드, 한국어·영어 16개 실제 WPF 캡처와 산출물 구조·버전·SBOM·SHA-256 검증을 포함한다. 직전 개발 MSIX의 WACK 전체 판정은 PASS였고 선택 blocked-executable 검사만 `ShellExecute` 때문에 FAIL이었다. 최종 MSIX보다 보고서가 오래됐으므로 관리자 권한으로 재검사하기 전에는 최종 WACK PASS로 판정하지 않는다.

### 물리 PC 출시 게이트

- [ ] Windows 10/11 깨끗한 환경의 설치·업데이트·삭제
- [ ] 기존 v0.9 Vault·PIN·신뢰·기록 보존
- [ ] 서로 다른 인터넷의 두 PC에서 재시작 자동 온라인과 양방향 전송
- [ ] 128MiB·1GiB·4GiB 이상, 다중 ZIP, 취소·거절·네트워크 단절

### Partner Center 출시 게이트

- [ ] 개발자 계정과 게시자 유형 확정
- [ ] 제품명·패키지 identity 예약 및 빌드 주입
- [ ] 개인정보·지원 공개 URL 게시
- [ ] Store 제출, 인증 통과, 가격·시장·출시일 확정

### 확정된 후속 버전

- **v1.1:** Windows Share Target
- **v1.2:** 수동 수락형 텍스트·클립보드 전송
- **v1.3:** 설치형 Windows 11 Explorer `IExplorerCommand`

## 단계별 로드맵

### 0단계 — 원인 확정과 작업 문서화

- [x] 수락 직후 크래시 로그 확보
- [x] `ProgressBar.Value`와 읽기 전용 `Percent`의 양방향 바인딩 충돌 확정
- [x] 오류창 중첩의 Dispatcher 재진입 원인 확정
- [x] P2P 대상 선택 UX 방향 확정
- [x] 10색 테마 컬러 피커 요구사항 정리
- [x] 다음 빌드 명세·구현 계획·TODO 작성

### 1단계 — P0 안정화 게이트

- [x] 두 진행률 바인딩을 `Mode=OneWay`로 고정
- [x] 바인딩 방향 회귀 테스트 추가
- [x] 치명적 오류 처리 단일 진입 게이트 추가
- [x] 동시 호출 단일 진입 테스트 추가
- [x] 비동기 명령·P2P 세션·송수신 백그라운드 오류 경계 추가
- [x] Client 전체 테스트 64건 통과
- [x] Core 73건·Server 7건 통과 및 Release 빌드 경고 0·오류 0
- [x] 실제 WPF 빈 상태 탭 전환·정상 종료·신규 크래시 로그 0건 확인
- [ ] 실제 A/B 수락 후 활성 진행 카드와 반복 탭 전환 확인

**통과 조건:** 수락된 전송 카드를 실제 A/B WPF 화면에 표시하고 탭을 전환해도 크래시와 반복 오류창이 없어야 한다. 코드·자동화 게이트는 통과했으며 실제 두 PC 검증만 남았다.

### 2단계 — P1 전송 UX와 테마

- [x] PC 카드 전체 클릭형 체크 선택 적용
- [x] 한 대 자동 선택 제거 및 사용자 명시 선택 적용
- [x] 전체 선택·전체 해제와 다중 선택 요약 적용
- [x] 상태 문구를 초록 `온라인`·빨강 `오프라인`으로 정리
- [x] 카드의 중복 이름·연결 공간 콤보·`직접` 문구 제거
- [x] 설정 탭에 시안 3의 압축형 5×2 10색 컬러 피커 추가
- [x] 클릭 즉시 적용, PC별 저장, 재실행 복원
- [x] 성공·오류·경고 의미색 유지
- [x] 압축 준비 단계·현재 파일·용량·퍼센트 표시 및 이벤트 폭주 제한
- [x] `Segoe MDL2 Assets` 아이콘 폴백 적용
- [x] 선택 탭 하단 포커스 테두리 잘림 수정 및 5개 탭 실제 렌더링 확인
- [x] 선택 탭 상·하를 각각 2px 더 줄인 최종 4면 테두리 실제 렌더링 확인
- [x] 연결 코드 입력 중 포커스를 유지해도 8번째 숫자에서 참여 버튼 즉시 활성화
- [x] 같은 패턴의 연결 공간·초대·승인·받기/거절 버튼 활성 상태 명시
- [x] 보내기 화면 좌우 제목 행 높이 공유 및 실선·점선 패널 상·하 그리드 일치

### 3단계 — 전송 회귀 및 실제 두 PC QA

- [x] 실제 PeerJS에서 한쪽 잠금·재실행 후 같은 신뢰 관계로 자동 재인증
- [x] 이미 온라인인 PC 새로고침 시 중복 연결과 거짓 오프라인 방지
- [x] 재접속 작업을 신뢰 PC당 하나로 제한해 무제한 Task 생성을 방지
- [x] 게스트 재실행 직후 1초 이내 첫 탐색을 시작하고 실제 시도만 재시도 단계를 소모
- [x] 5초 이상 열리지 않은 연결을 정리해 오래된 연결 번호가 새 연결을 막지 않도록 수정
- [x] 같은 연결 번호의 동시 교차 연결을 안정적인 한 방향으로 수렴
- [x] 실제 PeerJS 시간차 실행 테스트 3회 연속 통과

- [ ] 1KB 단일 파일 수락·완료
- [ ] 다중 파일 첫 이름 ZIP 및 `파일 N개` 표시
- [ ] 128MiB 이상 파일 수락·진행률·속도·예상시간·완료
- [ ] 전송 중 탭 20회 전환
- [ ] 거절 시 파일 바이트 미전송
- [ ] 직접 연결 실패 시 중계·업로드 대안 없음 확인
- [ ] 양쪽 SHA-256 일치
- [ ] 테스트 시간대 신규 치명적 로그 0건

### 4단계 — 동일 빌드 배포

- [x] 전체 테스트 211건 통과 (Client 129 + Core 75 + Server 7)
- [x] Release 빌드 경고 0·오류 0
- [x] staging 후보 게시물 검증
- [x] 표준 artifact 반영 후 staging과 SHA-256 일치
- [x] `.pcbridge`와 `다운로드` 보존
- [x] WiX 기반 `PCBridge-Setup.msi` 생성
- [x] 설치형과 포터블 저장 경로·PIN 분리
- [x] MSI 실제 설치·트레이 최소화·제거 및 사용자 데이터 보존 확인
- [ ] A와 B에 동일 빌드 설치 후 실행파일 SHA-256 일치
- [ ] 기존 PIN·장치 이름·신뢰 관계·히스토리 유지
- [ ] A→B 및 B→A 최종 수락 전송 통과

### 5단계 — v0.5 보안 보강과 서명 배포

- [x] P2P 엔진 자산을 내장하고 승인 SHA-256으로 실행 전 검증
- [x] WebView2 출처·탐색·호스트 기능과 메시지 크기 제한
- [x] 제어 메시지를 상대 장치 ID와 인증 연결 ID에 귀속
- [x] 파일명·manifest·취소 사유·JSON 경계값 검증
- [x] 기존 데이터를 유지하는 Vault v2 원자 이전과 DPAPI host pepper 적용
- [x] 알려진 취약 NuGet 패키지와 추적 저장소 비밀 패턴 0개 확인
- [x] EXE/MSI 선택적 Authenticode 서명·검증·실패 중단 파이프라인 구현
- [x] 전체 Release 테스트 247/247와 보안·소유권 분석 경고 0건 확인
- [x] 포터블 ZIP 사용자 데이터·외부 엔진 파일 미포함 및 v0.5.0/1.5.0 버전 확인
- [ ] 신뢰 코드서명 인증서로 EXE/MSI를 서명하고 Authenticode `Valid` 확인
- [ ] 두 물리 PC에서 동일 v0.5 해시, 기존 신뢰 관계 유지, 대용량 왕복 전송 확인

### 6단계 — v0.8 채널 결합 인증

- [x] 실제 WebRTC SHA-256 DTLS 지문을 로컬·원격 방향으로 추출
- [x] 양쪽 32바이트 challenge, DTLS 지문, 장치·연결 ID를 ECDSA proof로 결합
- [x] 신호 서버 MITM 형태의 다른 채널 릴레이와 과거 proof 재사용 거부
- [x] 페어링 hello·승인 서명·4자리 확인번호를 같은 DTLS 채널에 결합
- [x] 연결 코드 입력 10분당 5회 제한과 무응답 구버전 인증 종료
- [x] 설정 중첩 스크롤 제거, 빈 목록 숨김, 호스트·게스트 공통 확인번호 표시
- [x] Core 101 + Client 157 + Server 7 = 전체 265개 테스트 통과
- [x] 실제 PeerJS 페어링·자동 재연결·8MiB 전송과 WPF 설정 휠 스크롤 확인
- [x] v0.8.0 포터블 ZIP과 MSI 호환 버전 1.8.0 생성
- [ ] 신뢰 코드서명 인증서로 EXE/MSI를 서명하고 Authenticode `Valid` 확인
- [ ] 두 물리 PC를 같은 v0.8 빌드로 교체해 기존 신뢰 관계 자동 온라인 확인

### 7단계 — v0.9 온라인 복구 오류 상태 정리

- [x] 연결 실패 오류를 발생시킨 상대 PC ID와 현재 오류 문구에 귀속
- [x] 같은 PC의 Online 성공일 때만 해당 과거 연결 오류 제거
- [x] 다른 PC 연결 오류와 PIN·파일 등 현재 작업 오류 보존
- [x] PeerJS 상대 미등록 영문 오류를 자동 재탐색 한글 안내로 변경
- [x] 실제 PeerJS 상대 미등록→등록→재연결 및 양쪽 동시 연결 수렴 확인
- [x] Core 101 + Client 158 + Server 7 = 전체 266개 테스트 통과
- [x] v0.9.0 포터블 ZIP과 MSI 호환 버전 1.9.0 생성
- [ ] 학원 PC·노트북을 모두 v0.9로 교체해 하단 오류 자동 해제 확인

## 이후 후보

다음 안정화 빌드가 실제 두 PC에서 통과한 뒤에만 검토한다.

- 네트워크 진단 화면: 신호 서비스 접속, 직접 연결 상태, 실패 원인을 사용자 문구로 분리
- 전송 진행 이벤트 UI 갱신 빈도 측정 및 필요 시 제한
- 실행파일 SHA-256을 설정 화면에서 확인하는 정보 카드

### 명시적 보류

- `Windows 시작 시 실행`: 포터블 USB에서는 드라이브 문자 변경과 미연결 부팅 때문에 신뢰성이 낮다. 현재 설정 화면과 빌드에서는 제외하며, 설치형 또는 고정 경로 배포를 별도로 검토할 때만 다시 논의한다.

중계 서버, TURN, 클라우드 업로드, 자동 다운로드는 후보에 포함하지 않는다.
