# PC Bridge Store 자산 명세

## 패키지 자산

| 파일 | 크기 | 상태 |
| --- | --- | --- |
| `StoreLogo.png` | 50×50 | 생성 완료 |
| `Square44x44Logo.png` | 44×44 | 생성 완료 |
| `Square150x150Logo.png` | 150×150 | 생성 완료 |
| `StoreListing300x300.png` | 300×300 | 생성 완료 |
| `Wide310x150Logo.png` | 310×150 | 생성 완료 |

## Store 스크린샷

실제 1.0 Release 앱을 1366×900 PNG로 캡처했다. 테스트 데이터는 개인 경로·PIN·연결 코드를 포함하지 않는다.

1. 보내기 — 연결된 PC 다중 선택과 파일 선택
2. 받기 요청 — 파일명·크기·보낸 PC·받기/거절
3. 전송 현황 — 진행률·속도·예상 시간
4. 설정 — 한국어/English 선택과 테마

한국어와 영어 목록에 언어별 실제 화면을 사용한다. 합성 목업이나 구현되지 않은 기능을 표시하지 않는다.

검증 산출물은 `artifacts/v1-evidence/ui/`에 있다.

- 한국어·영어: `setup`, `locked`, `send`, `incoming`, `transfers`, `history`, `settings`
- 총 16개 PNG, 각 1366×900 (`settings-bottom` 양 언어 포함)
- 제품 창 실제 크기 1045×849를 흰 캔버스 중앙에 배치
- 선택 탭 테두리, 좌우 보내기 그리드, 설정 스크롤과 영문 장문 레이아웃을 육안 확인
