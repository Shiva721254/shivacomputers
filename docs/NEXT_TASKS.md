# Next Tasks — Shiva721254/shivacomputers

**Last updated:** 22 December 2026

## 1. Active PRs & engineering queue

*No open engineering PRs or GitHub issues in `Shiva721254/shivacomputers`.*

1. **Physical hardware test (when 2nd PC available):** Flash Rescue OS Release 1 ISO (`run 50861412811`) to USB and test alongside internal `ShivaAssist.exe` (`%LOCALAPPDATA%\ShivaComputers\shiva-assist-internal\`).

## 2. Owner-only operational & cleanup tasks

- **SDM (`infrastructure/`):** Deploy `main` (`cb531cd`, includes PR #77 child-list pagination fix) to STRATO VPS if not yet rolled out, and optionally run the first dry-run delivery.
- **VPS backups:** Weekly Windows Task `ShivaComputers-VPS-Backup-Verify` (Sundays 10:00 AM) runs `verify-backup-restore.ps1 -KeepEncryptedArchive` automatically.
