# Next Tasks — Shiva721254/shivacomputers

**Last updated:** 21 December 2026

## 1. Active PRs & engineering queue

1. **Review & merge PR #60 (`qa/acceptance-testing` → `develop`):** Automated WP-01 Docker PHP 8.5 + Playwright + WCAG 2.2 AA acceptance QA workflow (`.github/workflows/acceptance-qa.yml`, `qa/acceptance.cjs`).
2. **Review PR #50 (`feature/rescue-os-network-jobs` → `develop`):** `rescue-os: network check and SQLite job database (Stage C)` — verify read-only customer-disk invariants and tests before merge.
3. **Standalone repair-only website cutover:** Review and finalize `ShivaComputers-nl/shivacomputers-web` Draft PR #24 (`e187816`), verify WCAG 2.2 AA compliance, then deploy via `site.ps1 deploy main-web -SourceRepo ... -SourceCommit <sha>` when ready.
4. **SDM (`infrastructure/`):** Home-server installation and first dry-run delivery (independent reviewer rule applies to any new SDM code candidates).

## 2. Owner-only operational & cleanup tasks

- **SC-BMS (`products/bookkeeping/`):** Complete year-start checklist part C (test with December figures) ahead of 1 January 2027 real bookkeeping start.
- **Shiva Assist (`products/shiva-assist/`):** Finish second-PC testing and decide on code signing / public download page go-live.
- **VPS backups:** Periodically run `.\sites\vps-hosting\tools\verify-backup-restore.ps1 -KeepEncryptedArchive` to maintain independent off-host encrypted copies (verified live 21 Dec 2026).
- **Branch cleanup:** Delete already-merged remote branches on GitHub when convenient (e.g., `feature/bookkeeping-opening-invoices`, `feature/sdm-env-example`, `feature/sdm-health-page`, `local-work/assist-site`).
