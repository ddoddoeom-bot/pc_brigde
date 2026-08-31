# PC Bridge 오픈소스 고지

PC Bridge 1.0은 다음 주요 오픈소스 구성요소를 사용한다. 실제 제출 후보를 만들 때 NuGet 자산 파일과 배포 폴더를 다시 검사해 버전과 고지 누락이 없는지 확인한다.

| 구성요소 | 용도 | 라이선스/고지 위치 |
| --- | --- | --- |
| PeerJS | WebRTC 신호·DataChannel 연결 | 배포물 `P2pAssets/PEERJS-LICENSE.txt` |
| Microsoft WebView2 SDK | 내장 P2P 엔진 호스팅 | NuGet 패키지 고지 |
| WiX Toolset | MSI 빌드 | 빌드 의존성, MSI 런타임 미포함 |
| xUnit | 자동 테스트 | 개발 의존성, 제품 런타임 미포함 |

각 구성요소의 저작권은 해당 권리자에게 있다. PC Bridge라는 제품명과 별도 소스의 권리를 해당 오픈소스 라이선스가 대신하지 않는다.
