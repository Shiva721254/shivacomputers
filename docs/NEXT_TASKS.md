# Next Tasks — Shiva721254/shivacomputers

**Last updated:** 22 December 2026

## 1. Active PRs & engineering queue

1. **SDM (`infrastructure/`):** Independent review & merge of `fix/sdm-paginate-child-lists` PR (resolves `Partial` sync on repos with >100 workflow runs), then optional first dry-run delivery on STRATO VPS.
2. **Physical hardware test (when 2nd PC available):** Flash Rescue OS Release 1 ISO (`run 50861412811`) to USB and test alongside internal `ShivaAssist.exe` (`%LOCALAPPDATA%\ShivaComputers\shiva-assist-internal\`).

## 2. Owner-only operational & cleanup tasks

- **VPS backups:** Weekly Windows Task `ShivaComputers-VPS-Backup-Verify` (Sundays 10:00 AM) runs `verify-backup-restore.ps1 -KeepEncryptedArchive` automatically.
