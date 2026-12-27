# Next Tasks — Shiva721254/shivacomputers

**Last updated:** 27 December 2026

## 1. Active PRs & engineering queue

*The Janaki restricted preview proxy integration is merged (PR #84) and released (PR #85), off by default. Bookkeeping tasks live in `Shiva721254/boekhouding`, `HANDOVER.md`.*

- **SC-ARCH-002 P01–P05 complete & released to `main` (`8f79001`, PR #92):** PRs #88–#91 merged to `develop` (`59d88cd`), PR #92 merged to `main` (`8f79001`), and all 5 site/hosting CI workflows passed (including `vps-hosting · CI` end-to-end cutover rehearsal `run 52043456685`) plus local PHP 8.5.1 verification across all 3 sites.
- **Next — P06 owner-run STRATO VPS deploy:** Deploy `main` (`8f79001`) for `main-web`, `assist-site`, and `rescue-site` via `.\sites\vps-hosting\tools\site.ps1 deploy <site>` and verify with `.\sites\vps-hosting\tools\site.ps1 status` (confirming no stale `sources/main-web.env` pin remains on the VPS so `main-web` deploys from monorepo `sites/main-web/`).
- **Next — P07 owner-approved archival & cleanup:**
  - Copy verified `2026-12-26-p00b-complete/` backup to an off-device drive/storage.
  - Review/merge or close draft PR #87 (`docs/sc-arch-002-consolidation`).
  - Archive duplicate standalone GitHub repositories, close standalone `shiva-assist` PR #1, and delete leftover `feature/vps-remove-preview-hosts` branch.

1. **Physical hardware test (when USB stick + 2nd PC available):** Run `%LOCALAPPDATA%\ShivaComputers\shiva-usb-creator\ShivaUsbCreator.exe` to flash `shiva-rescue-os-0.2.1-amd64.iso` + copy `ShivaAssist.exe` to the `SHIVA-TOOLS` partition, then verify Rescue OS boot & diagnostics on a 2nd PC.

## 2. Owner-only operational & optional future tasks

- **SDM (`infrastructure/`):** Live & verified at `cb531cd` (read-only GitHub sync `Succeeded`, daily backups healthy). Optional write-mode dry-run delivery is deferred until automated SDM PR deliveries are wanted.
- **VPS backups:** Weekly Windows Task `ShivaComputers-VPS-Backup-Verify` (Sundays 10:00 AM) runs `verify-backup-restore.ps1 -KeepEncryptedArchive` automatically.

## Janaki Dental preview integration (review-only)

- The code is merged and released; activating it on the VPS is a separate owner decision.
- After both repositories' checks, owner-reviewed releases and secure artifact transfer/access/rollback prerequisites, seek separate operational approval as required. See [Janaki preview runbook](../sites/vps-hosting/JANAKI-PREVIEW.md).
