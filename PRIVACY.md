# Privacy policy / 개인정보 처리방침

PC Bridge does not operate any server. It has no account system, no analytics, no telemetry and no advertising.

PC Bridge는 자체 서버를 운영하지 않습니다. 계정, 분석 도구, 원격 측정, 광고가 없습니다.

## What leaves the PC / PC 밖으로 나가는 정보

To find the other PC on the network, PC Bridge has to talk to a few public services. Nothing else is sent anywhere.

- **Signalling server `0.peerjs.com` (PeerJS public cloud, HTTPS/WSS, port 443).** While the app is running it registers a randomly generated peer ID and exchanges WebRTC connection metadata (session descriptions and ICE candidates) so that two PCs can find each other. File names, file contents, transfer history and the PIN are never sent to it. PeerJS is an independent open-source project (MIT); its public server is not operated by PC Bridge.
- **STUN server `stun.l.google.com:19302` (Google).** Used to discover the public address of each PC so a direct WebRTC path can be attempted. Only network address information is exchanged.

PC Bridge refuses a connection whose only available path is a TURN relay, and it has no file server or cloud storage: file data travels directly between the two PCs over an encrypted WebRTC data channel (DTLS).

상대 PC를 찾기 위해 위 두 공개 서비스와 통신합니다. 파일 이름·내용·전송 기록·PIN은 신호 서버로 전송되지 않으며, 파일은 두 PC 사이 WebRTC 데이터 채널로만 직접 전송됩니다. TURN 중계 경로만 가능한 경우 앱이 연결을 거절합니다.

## What stays on the PC / PC에 남는 정보

Each Windows PC keeps its own device identity, PIN, trust list and transfer history in `.pcbridge/hosts/<HostKey>/` next to the executable (portable) or under `%LOCALAPPDATA%\PCBridge\.pcbridge` (installed). These files are protected with the PIN and with Windows DPAPI and are never uploaded. Received files are stored unencrypted in the download folder so that Windows Explorer can open them.

기기 신원·PIN·신뢰 목록·전송 기록은 해당 PC에만 저장되며 업로드되지 않습니다. 받은 파일은 탐색기에서 바로 열 수 있도록 다운로드 폴더에 평문으로 저장됩니다.

## Removing your data / 정보 삭제

Delete `.pcbridge` (portable) or `%LOCALAPPDATA%\PCBridge` (installed) and the download folder. Uninstalling the installed version does not delete these automatically.

## Third-party components / 제3자 구성 요소

- WebView2 Runtime (Microsoft) — required to run the embedded P2P engine.
- PeerJS (MIT) — see `P2pAssets/PEERJS-LICENSE.txt` in the release.

## Contact

Open an issue at <https://github.com/ddoddoeom-bot/pc_brigde/issues>.
