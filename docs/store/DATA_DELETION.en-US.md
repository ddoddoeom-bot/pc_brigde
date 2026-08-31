# PC Bridge Data Deletion

Last updated: August 31, 2026 · Contact: ddoddoeom@gmail.com

PC Bridge has no user account and stores no user files on a developer-operated server. Data deletion is performed on each Windows PC.

## Remove device data in the app

1. Open `Settings` in PC Bridge.
2. Select `Reset this PC`.
3. Confirm the reset.

This removes this PC's identity keys, trusted relationships, connection spaces, settings, and transfer history. It does not delete downloaded files, data on another PC, or another PC's history.

## Remove all local data after uninstalling

- Installed app: exit PC Bridge, then delete `%LOCALAPPDATA%\PCBridge`.
- Portable app: exit PC Bridge, then delete the `.pcbridge` folder beside the executable.
- To remove received files, review and delete them manually from the download folder.

Uninstalling the MSI or Microsoft Store app alone does not delete the user vault or downloaded files. This preservation policy allows a reinstall to recover existing connections.

For privacy questions or deletion assistance, contact `ddoddoeom@gmail.com`. Because there is no server-side account data, the developer cannot remotely erase files stored on a user's PC.
