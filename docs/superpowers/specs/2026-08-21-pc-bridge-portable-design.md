# PC Bridge Portable Design Specification

## Product

PC Bridge Portable is a Windows 10/11 portable file-transfer application for trusted personal devices. It runs from any writable folder or USB drive, keeps its identity with that portable folder, and transfers files only after the receiving device explicitly accepts a request.

## User outcomes

- Pair trusted portable instances with a short-lived eight-digit code and a visible four-digit verification number.
- Name each portable identity and show both that name and the current Windows host name in requests.
- Select one or more recipients explicitly; never broadcast by default.
- Require Accept or Reject before any file bytes move.
- Show progress, bytes, speed, ETA, pause/resume/cancel state, and Windows notifications on both sides.
- Keep device-scoped transfer history indefinitely until the user deletes it globally.
- Run without an installer, registry registration, or Windows service.

## Portable identity and storage

The executable resolves all paths relative to its application base directory:

- 다운로드/: plaintext completed downloads.
- .pcbridge/secure.dat: PIN-encrypted device profile and credentials.
- .pcbridge/temp/: resumable partial transfer files.
- .pcbridge/logs/: diagnostic logs without file contents or secrets.

Moving the complete folder keeps the same device name and trust. The current host name is informational and changes with the Windows computer. A copied identity may have only one active server session at a time. Creating a separate portable device must generate a new identity.

## Security model

- Pairing codes contain eight decimal digits, expire after ten minutes, and are single-use.
- Pairing approval shows a four-digit verification number on both devices.
- Each portable identity owns a random device ID and 256-bit API secret.
- The eight-digit unlock PIN is separate from pairing and encrypts profile credentials, trusted metadata, and local settings with PBKDF2-SHA256 and AES-GCM.
- PIN failures use progressive delays and never wipe downloads automatically.
- Downloaded files remain plaintext by explicit product decision.
- Production traffic requires HTTPS. The development server may use HTTP on localhost.
- File names, size, hash, and intended recipients are sent before acceptance; file bytes are not.

## Device trust and routing

Trusted devices remain registered independently of transfer routing. A request contains explicit recipient device IDs. A file received by one device is never forwarded transitively. Multi-recipient requests track acceptance, progress, and completion per recipient.

A receive-only policy disables outgoing requests and watched-folder uploads for that portable identity while still allowing Accept and Reject. The server enforces this policy.

## Transfer lifecycle

1. Sender selects files or a folder and explicit recipients.
2. Client computes size and SHA-256 and submits metadata only.
3. Receiver hears one grouped request sound and sees sender identity, current host, file list, and total size.
4. Receiver accepts or rejects. Rejecting transfers no bytes.
5. Sender hears an acceptance sound. Once any recipient accepts, upload starts.
6. Server stores only an in-flight temporary payload. Upload and download support offsets for resume.
7. Receiver writes a .partial file under .pcbridge/temp, verifies SHA-256, then moves it to 다운로드 without overwriting an existing file.
8. Receiver acknowledges successful storage. Only then is delivery Complete.
9. Sender and receiver hear completion sounds. Server deletes payload after all recipients are terminal or the transfer expires.

Folders are packaged as ZIP files for transport. A watched folder may create grouped transfer requests automatically, but receivers must still accept each group.

## History

History is visible only to participating devices. A device-wide activity view is the union of transfers in which that device participated. New devices never inherit unrelated pair histories.

Each entry records transfer ID, sender, recipients, file metadata, start time, acceptance time, verified completion time, per-recipient status, and SHA-256. It is an operational receipt, not a legal certificate.

Deleting one item, a pair history, or all history removes the record from every participating device and the server. It never deletes downloaded files.

## Notifications and anti-spam

- Receiver: sound and toast for a new grouped request.
- Sender: sound and toast when a recipient accepts.
- Both: sound and toast after verified completion.
- Rejection: visible notification without sound.
- Multiple files in one request produce one sound.
- Repeated requests from one device are grouped and capped.
- Windows Focus Assist and per-device mute are respected where the platform exposes them.

## Primary screens

1. First-run profile and PIN creation.
2. Unlock screen.
3. Trusted device dashboard and presence.
4. Pairing create/join/approve panel.
5. Send panel with explicit recipient selection and drag/drop.
6. Incoming request panel with Accept and Reject.
7. Active transfer queue with progress, speed, ETA, pause, resume, and cancel.
8. Device-scoped history with destructive confirmation.
9. Settings for receive-only mode, notification sound, server URL, and portable reset.

## Failure handling

- Offline device: metadata waits; no ETA is shown until an active stream exists.
- Network loss: retain partial payload and resume from the last confirmed offset.
- USB removal: stop safely and resume from .partial when the same portable folder returns.
- Insufficient space or read-only media: disable Accept with a concrete explanation.
- FAT32 and files over 4 GiB: reject before transfer and recommend exFAT or NTFS.
- Hash mismatch: do not finalize; retry or mark failed.
- Name collision: append (1), (2), and so on; never overwrite silently.
- Duplicate identity session: reject the second concurrent session.

## MVP acceptance criteria

- A signed-ready portable client builds for win-x64 without an installer.
- Two clients can pair, approve, request, accept, upload, download, verify, and complete through the server.
- No file bytes move before acceptance.
- Sender and receiver show observable progress and ETA during active transfer.
- Interrupted upload/download resumes.
- Receive-only is enforced by the server.
- History is participant-scoped and global deletion preserves downloaded files.
- Automated tests cover vault encryption, pairing expiry/approval, permission enforcement, transfer transitions, resume offsets, history filtering, and deletion.
