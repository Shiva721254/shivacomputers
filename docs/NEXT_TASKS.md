# Next Tasks — Shiva721254/shivacomputers

**Last updated:** 30 December 2026

## 1. Active PRs & engineering queue

*The Janaki restricted preview proxy integration is merged (PR #84) and released (PR #85), off by default. Bookkeeping tasks live in `Shiva721254/boekhouding`, `HANDOVER.md`.*

- **No active engineering blockers.** All 3 public websites (`shivacomputers.nl`, `assist.shivacomputers.nl`, `rescue.shivacomputers.nl`), the Mollie `unlock-api`, the 22 KB Shiva Assist auto-updating launcher (`0.1.2`), SDM (`cb531cd`), and Rescue OS Release 2 (Stages 1 & 2) are complete and verified.
- **Optional future product milestones:**
  - **Shiva Rescue OS `0.3.0` ISO build:** Trigger the `rescue-os-ci.yml` live ISO + VM disk-safety build on `main` after releasing PR #121 (`develop` → `main`).
  - **Mollie automatic recurring subscriptions (optional):** Add Mollie Customers + Mandates + Subscription webhooks to `ShivaAssist.UnlockApi` if automatic monthly/yearly auto-renewal is desired later (current one-time, monthly, and yearly checkouts all work and issue timed `SHIVA-1` unlock codes).

## 2. Owner-only operational & housekeeping tasks

- **Mollie live key switch:** Once Mollie approves your live account and enables iDEAL + Credit/Debit Card, replace the test key in `/srv/web/config/unlock-api.env` on the STRATO VPS with your `live_...` key, restart `unlock-api`, and run one real payment check.
- **Windows code signing (optional, paid):** Sign `ShivaAssistLauncher` and `ShivaAssist` with a Windows code-signing certificate to remove the SmartScreen warning for new users.
- **Off-device backup:** Copy verified `2026-12-26-p00b-complete/` backup to an external drive or off-device cloud storage.
- **Branch cleanup (optional):** Delete old merged `feature/*` and `docs/*` branches on GitHub when convenient.
- **SDM (`infrastructure/`):** Live & verified at `cb531cd` (read-only GitHub sync `Succeeded`, daily backups healthy). Optional write-mode dry-run delivery is deferred until automated SDM PR deliveries are wanted.
- **VPS backups:** Weekly Windows Task `ShivaComputers-VPS-Backup-Verify` (Sundays 10:00 AM) runs `verify-backup-restore.ps1 -KeepEncryptedArchive` automatically.

## Janaki Dental preview integration (review-only)

- The code is merged and released; activating it on the VPS is a separate owner decision. See [Janaki preview runbook](../sites/vps-hosting/JANAKI-PREVIEW.md).
