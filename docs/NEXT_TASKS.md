# Next Tasks — Shiva721254/shivacomputers

**Last updated:** 21 December 2026

## 1. Active PRs & engineering queue

1. **Merge `SC-STD-003` rollout PR (`docs/sc-std-003-integration` → `develop`):** Owner review and merge of the AI resource optimization documentation structure for the monorepo.
2. **Review PR #50 (`feature/rescue-os-network-jobs` → `develop`):** `rescue-os: network check and SQLite job database (Stage C)` — verify read-only customer-disk invariants and tests before merge.
3. **Decide `shivacomputers.nl` deployment source of truth:** Decide whether `sites/vps-hosting/` should add a pinned standalone-source deploy bridge for `ShivaComputers-nl/shivacomputers-web` (unblocking Draft PR #24) or sync the repair-only changes into `sites/main-web/`.
4. **SDM (`infrastructure/`):** Home-server installation and first dry-run delivery (independent reviewer rule applies to any new SDM code candidates).

## 2. Owner-only operational & cleanup tasks

- **SC-BMS (`products/bookkeeping/`):** Complete year-start checklist part C (test with December figures) ahead of 1 January 2027 real bookkeeping start.
- **Shiva Assist (`products/shiva-assist/`):** Finish second-PC testing and decide on code signing / public download page go-live.
- **VPS backups:** Verify an independent off-host backup copy and restore drill.
- **Branch cleanup:** Delete already-merged remote branches on GitHub when convenient (e.g., `feature/bookkeeping-opening-invoices`, `feature/sdm-env-example`, `feature/sdm-health-page`, `local-work/assist-site`).
