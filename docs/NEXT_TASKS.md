# Next Tasks — Shiva721254/shivacomputers

**Last updated:** 25 December 2026

## 1. Active PRs & engineering queue

*Janaki restricted preview proxy integration under preparation on a separate review branch; other queue entries unchanged.*

1. **Physical hardware test (when USB stick + 2nd PC available):** Run `%LOCALAPPDATA%\ShivaComputers\shiva-usb-creator\ShivaUsbCreator.exe` to flash `shiva-rescue-os-0.2.1-amd64.iso` + copy `ShivaAssist.exe` to the `SHIVA-TOOLS` partition, then verify Rescue OS boot & diagnostics on a 2nd PC.

## 2. Owner-only operational & optional future tasks

- **SDM (`infrastructure/`):** Live & verified at `cb531cd` (read-only GitHub sync `Succeeded`, daily backups healthy). Optional write-mode dry-run delivery is deferred until automated SDM PR deliveries are wanted.
- **VPS backups:** Weekly Windows Task `ShivaComputers-VPS-Backup-Verify` (Sundays 10:00 AM) runs `verify-backup-restore.ps1 -KeepEncryptedArchive` automatically.

## Janaki Dental preview integration (review-only)

- Review and run the isolated VPS-hosting CI for `feature/janaki-restricted-preview-caddy`; verify opt-in credential isolation, managed recreation/rollback and existing-site continuity. No live operation or merges authorized by this branch.
- After both repositories' checks, owner-reviewed releases and secure artifact transfer/access/rollback prerequisites, seek separate operational approval as required. See [Janaki preview runbook](../sites/vps-hosting/JANAKI-PREVIEW.md).
