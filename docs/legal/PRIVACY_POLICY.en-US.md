# PC Bridge Privacy Policy

Effective: August 31, 2026 · Contact: ddoddoeom@gmail.com

PC Bridge does not use accounts or advertising, and it does not store transferred files, file names, transfer history, or PINs on a developer-operated server. To establish a WebRTC connection between PCs approved by the user, the app uses the public PeerJS signaling service and STUN services. Peer identifiers, SDP, ICE candidates, IP addresses, and other connection metadata may therefore be processed by those services and network providers. File contents travel only over a WebRTC DataChannel between the two PCs; PC Bridge does not provide a TURN or file-relay fallback.

Device keys, trusted PCs, settings, and transfer history remain in a local vault. The installed Windows app uses `%LOCALAPPDATA%\PCBridge`; the portable app uses `.pcbridge` beside the executable. Received files are stored as ordinary, unencrypted files in the download folder. The app never accepts a file automatically: the user must choose Accept or Reject for every request.

The app sends no telemetry. Crash diagnostics remain in the local `logs` folder and are bounded to omit exception messages, PINs, private keys, complete file paths, and file contents. Settings can create a support ZIP through `Export diagnostics`; users should review it before sending. “Delete all history” removes transfer records, not downloaded files. `Reset this PC` removes this PC's identity keys, connections, settings, and history while preserving downloaded files. To remove all local app data, exit PC Bridge and delete the relevant `.pcbridge` or `%LOCALAPPDATA%\PCBridge` folder. Follow the separate data deletion guide for the complete procedure.

Material changes will update the effective date and the release notes.
