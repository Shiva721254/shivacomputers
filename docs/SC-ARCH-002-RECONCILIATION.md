# SC-ARCH-002 — Reconciliation & Branch Disposition Record (P00-B through P07 — Complete)

**Date:** 26–28 December 2026  
**Target monorepo:** `Shiva721254/shivacomputers` (`develop` `003742d`, `main` `8f79001` via PR #92)  
**Status:** **COMPLETE.** P00-B (local verified; off-device copy optional/deferred by owner), P01 (PRs #88–#90 merged), P02 (verified, zero missing product files), P03/P04 (PR #91 merged), P05 (verified via `vps-hosting · CI` run `52043456685` + local PHP 8.5.1 suites), P06 (live on STRATO VPS at `8f79001`, healthy), **P07 (PR #87 & standalone `shiva-assist` PR #1 closed; all 5 duplicate `ShivaComputers-nl/*` repositories archived on 28 December 2026; branches kept per owner preference)**.

---

## 1. P00-B — Verified Full Backups & Local Preservation

Private backup location: `C:\Users\shiva\Documents\Codex\2026-12-26\new-chat\SC-ARCH-002-backups\2026-12-26-p00b-complete\`

- **6/6 remote repositories** mirrored non-shallow (`git clone --mirror`), bundled (`git bundle create --all`), SHA-256 checksummed, and independently restored twice (`*-from-mirror.git` and `*-from-bundle.git`) with `git fsck --full --strict` PASS, exact ref/symref match, `124/124` API PR head commits recovered, `0` GitHub Releases/assets, `0` LFS/submodules, and `0` drift before/during/after backup.
- **8/8 local checkouts** inspected read-only (0 dirty working trees, 0 stashes, 0 sensitive ignored files). All 10 unique local-only/reflog commits not present on GitHub (9 in `ShivaComputers`, 1 in `sc-web-release-001`) were preserved in isolated snapshots/bundles and verified recoverable via isolated restores.
- **Off-device copy:** Deferred by owner decision (26 Dec 2026); local verified backup remains intact alongside untouched prior Codex evidence.

---

## 2. P01 — Website Reconciliation (Separate Integration Tracks)

| Module | Standalone Origin | Integration Branch / PR | Reconciliation Summary | Local Verification |
|---|---|---|---|---|
| `sites/main-web/` | `ShivaComputers-nl/shivacomputers-web` `main` (`e2449d3`) | `feature/p01-reconcile-main-web` (PR #88) | Synced to authoritative repair-only live site (incl. PR #32/#33 hero contact details + `support@shivacomputers.nl`, `MAIL_TO` override). Updated `qa/acceptance.cjs` to assert 301 redirects on legacy `/en/services` & `/nl/services`. | PHP 8.5.1 lint 87/87 PASS; PHPUnit 235/235 PASS (1,377 assertions); CI `phpunit` + `shellcheck` PASS |
| `sites/assist-site/` | `ShivaComputers-nl/shiva-assist-site` `master` (`ef0424f`) | `feature/p01-reconcile-assist-site` (PR #89) | Applied repair-only `shiva-nav` 1.1.0 + `SharedNavigationTest.php` while preserving newer monorepo internal technician-only notice (`febd210`), hardened `src/Releases/` (`1447f0e`), `.htaccess`, and `tools/deploy.ps1`. | PHP 8.5.1 lint 43/43 PASS; `releases.json` PASS; PHPUnit 139/139 PASS (3,807 assertions); CI PHP 8.2–8.5 PASS |
| `sites/rescue-site/` | `ShivaComputers-nl/shiva-rescue-site` `main` (`d6e7090`) | `feature/p01-reconcile-rescue-site` (PR #90) | Applied repair-only `shiva-nav` 1.1.0 + `AppTest.php` while preserving `.htaccess` and `tools/deploy.ps1`. | PHP 8.5.1 lint 19/19 PASS; PHPUnit 20/20 PASS (394 assertions) |

Deployment pins in `sites/vps-hosting/sources/main-web.env` were **not** changed in P01 (cutover belongs to P05/P06).

---

## 3. P02 — Product Origins & 50-Branch Disposition

### Product origin verification
- **`products/shiva-assist/`:** Both standalone `main` (`4614c77`) and open PR #1 `codex/software-inventory` (`625382a`, 55 commits) are **exact ancestors** of monorepo `develop` (`0526dff`). Tree comparison vs `codex/software-inventory`: `137` identical, `10` updated in monorepo, `0` files missing from standalone, `4` additional files in monorepo. Local check: `check_translations.py` 656 templates / 0 problems; xUnit 273/274 PASS (1 Windows non-elevated symlink privilege test — passes on Windows CI).
- **`products/rescue-os/`:** Standalone `main` (`e689f07`) is an **exact ancestor** of monorepo `develop`. Monorepo added 45 files (Stage B/C/D); only `src/ShivaRescue.CLI/Composition.cs` was refactored/replaced during Stage B/C/D. Local check: 197/201 unit tests PASS + 12/12 AppTests PASS (4 Linux-only `LinuxNetworkDiagnosticsTests` fail on Windows host, pass on `ubuntu-latest` CI).
- **`products/usb-creator/`:** Exclusively in monorepo `develop`; preserved intact. Local check: 8/8 xUnit tests PASS.

### Disposition of all 50 remote branches
- **44 of 50 branches** are already merged/ancestors of their repository's default branch (`develop`/`main`/`master`).
- **6 branches ahead of their default branch:**
  1. `Shiva721254/shivacomputers` `docs/sc-arch-002-consolidation` (`b64c48d`, +1): Draft PR #87 (`docs/SC-ARCH-002.md`). Keep open for review/merge.
  2. `Shiva721254/shivacomputers` `feature/vps-remove-preview-hosts` (`8e9f6a3`, +2): Post-merge leftover from PR #73. Safe to clean up in P07 with owner consent.
  3. `ShivaComputers-nl/shivacomputers-web` `claude/deploy-release-folders` (`4b5cf57`, +1): Superseded PowerWeb Option B deploy branch; preserved in P00-B mirror.
  4. `ShivaComputers-nl/shivacomputers-web` `codex/browser-qa-repaired-20261222` (`0184e58`, +2): QA-only audit branch; preserved in P00-B mirror.
  5. `ShivaComputers-nl/shivacomputers-web` `codex/final-acceptance-qa` (`682a02c`, +1): QA-only acceptance branch; preserved in P00-B mirror.
  6. `ShivaComputers-nl/shiva-assist` `codex/software-inventory` (`625382a`, +55 vs standalone `main`): Already an exact ancestor of monorepo `develop` with 0 missing files; safe to close standalone PR #1 in P07 with owner consent.

---

## 4. P03 & P04 — Workspace, Standards & CI Hardening

- Added `sites/vps-hosting` and `products/usb-creator` to `shivacomputers.code-workspace`.
- Added `.github/workflows/rescue-site-ci.yml` (PHP 8.2–8.5 matrix, `composer validate --strict --no-check-lock`, PHP lint, PHPUnit; read-only).
- `SC-STD-001` callable-length note: root `AGENTS.md` enforces target 10 / existing threshold 12 / absolute max 15 physical body lines on all new or modified code without mass-refactoring untouched legacy code.

## 5. P05 Verification & Remaining Owner-Gated Phases (P06–P07)

- **P05 (Complete — 27 December 2026):**
  - PRs #88, #89, #90, and #91 merged into `develop` (`59d88cd`); release PR #92 merged into `main` (`8f79001`).
  - CI verification on PR #92: `vps-hosting · CI` (`run 52043456685`, `shellcheck` + 6m12s `end-to-end` monorepo cutover & standalone-rollback rehearsal), `main-web · Acceptance QA (WP-01)` (`52043456604`), `main-web · Tests` (`52043456660`), `assist-site · CI` (`52043456657`), and `rescue-site · CI` (`52043456619`) all **PASS**.
  - Local PHP 8.5.1 verification on `develop` (`59d88cd`): `sites/main-web` (87/87 lint, 235/235 PHPUnit), `sites/assist-site` (43/43 lint, valid `releases.json`, 139/139 PHPUnit), `sites/rescue-site` (19/19 lint, 20/20 PHPUnit), and `shiva-nav/` parity (`main-web` 2.1.0; `assist-site` & `rescue-site` byte-identical 1.1.0) all **PASS**.
- **P06 (Complete — verified 28 December 2026):** `.\sites\vps-hosting\tools\site.ps1 status` confirmed `main-web`, `assist-site`, and `rescue-site` are all running monorepo `main` (`8f79001`) and healthy on the STRATO VPS (Disk: 17% of 116G; previous images including `ext-e2449d3` retained for instant rollback).
- **P07 (Complete — 28 December 2026, owner-approved):**
  - Closed draft PR #87 (`Shiva721254/shivacomputers#87`) as superseded by P00-B–P06.
  - Closed standalone PR #1 (`ShivaComputers-nl/shiva-assist#1`, `codex/software-inventory` already verified ancestor of monorepo).
  - Archived (read-only) all 5 duplicate standalone repositories under `ShivaComputers-nl`: `shivacomputers-web`, `shiva-assist-site`, `shiva-rescue-site`, `shiva-assist`, and `shiva-rescue-os` (all verified `isArchived: true`).
  - Branches retained per owner preference; off-device copy of `2026-12-26-p00b-complete/` remains optional owner hygiene.
