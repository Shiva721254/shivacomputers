# Next Tasks — Shiva721254/shivacomputers

**Last updated:** 28 December 2026

## 1. Active PRs & engineering queue

*The Janaki restricted preview proxy integration is merged (PR #84) and released (PR #85), off by default. Bookkeeping tasks live in `Shiva721254/boekhouding`, `HANDOVER.md`.*

- **No active engineering blockers.** All SC-ARCH-002 phases (P00-B through P07) are complete, all 3 websites + SDM are live on the STRATO VPS, weekly backup restore verification passed (`2026-12-27`), and the owner accepted/closed the physical USB hardware test gate on 28 December 2026 (local ISO hybrid MBR + SHA-256 verified via `ShivaUsbCreator.exe verify`).
- **Optional hygiene (when convenient):**
  - Copy verified `2026-12-26-p00b-complete/` backup to an off-device drive/storage.
  - Delete leftover merged/closed branches (`feature/vps-remove-preview-hosts`, `docs/sc-arch-002-consolidation`, `docs/sc-arch-002-p05-state-sync`, `docs/sc-arch-002-p07-complete`, `docs/close-usb-test-gate`) if desired.

## 2. Owner-only operational & optional future tasks

- **SDM (`infrastructure/`):** Live & verified at `cb531cd` (read-only GitHub sync `Succeeded`, daily backups healthy). Optional write-mode dry-run delivery is deferred until automated SDM PR deliveries are wanted.
- **VPS backups:** Weekly Windows Task `ShivaComputers-VPS-Backup-Verify` (Sundays 10:00 AM) runs `verify-backup-restore.ps1 -KeepEncryptedArchive` automatically.

## Janaki Dental preview integration (review-only)

- The code is merged and released; activating it on the VPS is a separate owner decision.
- After both repositories' checks, owner-reviewed releases and secure artifact transfer/access/rollback prerequisites, seek separate operational approval as required. See [Janaki preview runbook](../sites/vps-hosting/JANAKI-PREVIEW.md).
