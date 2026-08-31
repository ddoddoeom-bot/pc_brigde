# Microsoft Store Certification Notes

Product: PC Bridge 1.0.0

## Reviewer context

- PC Bridge is an account-free, direct PC-to-PC file transfer app.
- File contents are not uploaded to a server. They travel between two running Windows PCs over a WebRTC DataChannel.
- There is no TURN or file-relay fallback, so direct connectivity can fail under restrictive NAT or firewall policies.
- Files are never accepted automatically. The receiving PC must choose `Accept` or `Reject` for every request.
- No personal PIN or permanent invitation code needs to be provided to certification.

## Two-PC reproduction

1. Install the same 1.0.0 build on two Windows PCs and launch PC Bridge.
2. On each PC, create a different device name and an arbitrary reviewer-chosen eight-digit numeric PIN.
3. On PC A, open `Settings` > `Connection management`, create a connection space, and select `Create guest invitation code`.
4. Enter the displayed eight-digit connection code on PC B and select `Join connection space`.
5. On PC A, verify PC B's device name and that the verification number matches on both PCs, then approve the request.
6. Confirm that each Send screen shows the other PC as `Online`.
7. On PC A, select a small test file, select PC B, and start the transfer.
8. On PC B, open `Incoming requests`, verify the file name and size, then select `Accept`.
9. Verify completion in `Transfers` and `History`, then repeat in the opposite direction.
10. Exit and relaunch one app, unlock it, and verify that the peer returns online without another invitation code.

## Diagnostics and support

`Export diagnostics` in Settings creates a ZIP containing app/system versions and bounded, message-free crash diagnostics. Do not include PINs, connection codes, private keys, transferred files, or full file paths in certification notes or support email.

Support: ddoddoeom@gmail.com
