# Next Tasks — Shiva721254/shivacomputers

**Last updated:** 21 December 2026

## 1. Active PRs & engineering queue

1. **Rescue OS Release 1 ISO (`products/rescue-os/`):** Trigger `rescue-os-ci.yml` (`build_iso=true`) on `main` (`08e5e7a`) so the downloadable ISO artifact includes `jobs prune`, then flash and test on a USB stick.
2. **Bookkeeping separation (`products/bookkeeping/`):** Once the new STRATO domain is ready, migrate SC-BMS into its own repository/project and remove `products/bookkeeping/` from this monorepo.
3. **SDM (`infrastructure/`):** STRATO VPS installation (`31.70.201.179`, isolated Compose project `sdm`, SSH tunnel only — home server retired) and first dry-run delivery (independent reviewer rule applies to any new SDM code candidates).

## 2. Owner-only operational & cleanup tasks

- **VPS backups:** Weekly Windows Task `ShivaComputers-VPS-Backup-Verify` (Sundays 10:00 AM) runs `verify-backup-restore.ps1 -KeepEncryptedArchive` automatically.
- **Branch cleanup:** Delete already-merged remote branches on GitHub when convenient (e.g., `feature/bookkeeping-opening-invoices`, `feature/sdm-env-example`, `feature/sdm-health-page`, `local-work/assist-site`).
