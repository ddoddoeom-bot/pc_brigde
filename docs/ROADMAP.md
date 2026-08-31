# PC Bridge 로드맵

최종 갱신: 2026-08-31

## 현재 상태

**v0.9 온라인 복구 상태 정리 완료 — 실제 학원 PC·노트북 교체 검증 대기**

시안 1의 카드 전체 다중 선택, 전체 선택·전체 해제, 명시적 선택 요약과 P2P 전용 규칙을 유지한다. v0.8에서는 WebRTC DTLS 지문과 양쪽 연결 난수, 저장된 ECDSA 장치 키를 결합해 신호 서버 MITM과 과거 인증 proof 재전송을 차단했다. v0.9에서는 상대 PC가 뒤늦게 온라인이 되었는데도 이전 PeerJS 실패 문구가 하단에 남는 상태 소유권 문제를 수정하고 영문 오류를 사용자용 한글 안내로 바꿨다. 기존 Vault·PIN·신뢰 PC·연결 공간·기록은 바꾸지 않는다. 현재 앱 버전은 0.9.0, MSI 설치 순서용 호환 버전은 1.9.0이다. 신뢰 코드서명 인증서 적용과 두 물리 PC의 128MiB 이상 장시간 전송·네트워크 단절은 최종 배포 게이트로 남긴다.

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

## 상업 출시 방향 — 다음 저장소·세션에서 진행

- [ ] 사용자가 새 상업용 저장소를 만든 뒤 현재 Git 이력과 기준 커밋 `d8be073`을 가져온다.
- [ ] 현재 저장소는 Windows 기능 기준선으로 보존하고 두 저장소에서 같은 기능을 동시에 수정하지 않는다.
- [ ] Windows 판매 준비와 신뢰 코드서명·물리 PC P0 QA를 먼저 완료한다.
- [ ] Microsoft Store용 MSIX를 첫 상업 판매 채널로 출시한다.
- [ ] Windows 출시 안정화 뒤 Mac↔Windows 공용 프로토콜 클라이언트를 개발한다.
- [ ] 공증 DMG 공개 베타 후 Mac App Store Sandbox 빌드를 검토한다.
- [ ] 자체 홈페이지·통합 결제·라이선스는 Store 운영과 Mac 베타 이후 별도 프로젝트로 보류한다.
- [ ] Steam과 휴대폰 앱은 현재 상업 출시 범위에 포함하지 않는다.

이 절은 방향 기록만 수행한다. 새 저장소 생성, Store 계정 등록, 결제와 Mac 구현은 다음 세션에서 사용자의 명시적 시작 지시 후 진행한다.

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
