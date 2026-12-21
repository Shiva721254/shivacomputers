# Project State — Shiva721254/shivacomputers (Monorepo)

**Last verified:** 21 December 2026 (at `origin/develop` `f7bdc7a`, `origin/main` `90ddcf0`)

## 1. Branch and verified baseline

| Ref | Verified SHA | Notes |
|---|---|---|
| `origin/develop` | `f7bdc7a` | PR #54–#55, PR #57 (WCAG 2.2 AA product-card fix), PR #58 (WP-02 backup restore verifier) merged; PR #60 (`qa/acceptance-testing`) open |
| `origin/main` | `90ddcf007d01ecd308521fcd148c0361e71b019f` | PR #59 released; live VPS `main-web` deployed on PHP 8.5 (`07b89f4` kept for rollback) |
| Open PR #50 | `feature/rescue-os-network-jobs` → `develop` | `rescue-os: network check and SQLite job database (Stage C)` |

## 2. Monorepo areas and status

| Folder | What it is | Stack | Current status |
|---|---|---|---|
| `products/bookkeeping/` | **SC-BMS** (`boekhouding.shivacomputers.nl`) | PHP 8.2+ (STRATO 8.5), FastRoute MVC, MariaDB/PDO, Vue 3 + Vite + TS | **Active, live** on STRATO PowerWeb (real bookkeeping starts 1 Jan 2027). Nightly encrypted backup at 03:00. |
| `sites/vps-hosting/` | STRATO VPS hosting stack (`shiva-web`): Caddy + per-site Docker containers, deploy/rollback, backup verifier | Docker, Caddy, Bash, PowerShell | **Live** on STRATO VPS (`main-web` running `90ddcf0` PHP 8.5 with `/release.txt`; `rescue-site` and `assist-site` preview running `07b89f4`). Live read-only backup restore verified 21 Dec 2026 (`web-20261221-0330.tar.gz.enc`, 5/5 PASS). |
| `sites/main-web/` | `shivacomputers.nl` bilingual PHP MVC site | PHP 8.5, PHPUnit | **Live** via `sites/vps-hosting/` (`90ddcf0`, PHPUnit 247/247 PASS, WP-01 Playwright + WCAG 2.2 AA 94/94 PASS). Standalone `ShivaComputers-nl/shivacomputers-web` Draft PR #24 (`e187816`) remains pending owner go-live decision. |
| `sites/assist-site/` | `assist.shivacomputers.nl` + read-only `data/releases.json` API | PHP 8.2+, no DB, no JS | Active; preview on VPS `shiva-web`. |
| `sites/rescue-site/` | `rescue.shivacomputers.nl` product page | PHP | Live via `sites/vps-hosting/`. |
| `products/shiva-assist/` | **Shiva Assist** Windows diagnose-and-safe-repair app | C# / .NET 10, WPF, xUnit | Owner testing on second PC; unsigned (code signing undecided). |
| `products/rescue-os/` | **Shiva Rescue OS** read-only Linux diagnostics | C# / .NET 10, shell | Active again; Stage C PR #50 (`feature/rescue-os-network-jobs`) open. |
| `infrastructure/` | **Shiva DevOps Manager (SDM)** private control plane | .NET 10 API + worker, EF Core/PostgreSQL, Vue 3 SPA | Phases 1–4 + PR #39 (`feature/sdm-delivery-retry-cancel`) merged; not yet deployed to home server. |
| `engineering/` | Engineering notes, standards, historical evidence | Markdown / JSON | Reference archive (exclude from routine scans). |

## 3. Owner-approved business separation direction

- **ShivaComputers.nl:** Computer repair, maintenance, and support.
- **SannaSoft.com:** Software design and development (separate repository exception approved 16 Dec 2026).
- **ShivaComputers.org:** Central project information.
- **Bookkeeping:** Independent application (`boekhouding.shivacomputers.nl`).
- **Infrastructure:** Separate operational concern.

*Note:* Source code in `sites/main-web/` still reflects the combined site; repair-only integration is staged in standalone `ShivaComputers-nl/shivacomputers-web` Draft PR #24 pending the owner's deployment source-of-truth decision.

## 4. Existing blockers and open gates

- **Main website source-of-truth decision:** Live VPS `main-web` runs monorepo `main` (`90ddcf0`, PHP 8.5) via `sites/vps-hosting/`, which now supports deploying a pinned standalone commit (`site.ps1 deploy main-web -SourceRepo ... -SourceCommit <sha>`). Standalone `ShivaComputers-nl/shivacomputers-web` Draft PR #24 (`e187816`) awaits owner review/un-drafting before cutover.
- **VPS backups:** Nightly encrypted archives run on VPS (03:30) and live read-only restore + off-host encrypted copy were verified 21 Dec 2026 via `sites/vps-hosting/tools/verify-backup-restore.ps1`. Keep running periodically for off-host retention.
- **Go-live decisions:** Shiva Assist code signing & download page; SDM home-server install and dry-run delivery; Rescue OS Stage C PR #50 review.

## 5. Authorization boundaries

- **Agent allowed:** Branch off `develop`, implement scoped changes, run local tests, commit, push feature/docs branches, and open PRs into `develop`.
- **Owner-only (always ask first):** Merging `develop` → `main`, any production deploy (STRATO VPS or PowerWeb), deleting branches/data, rotating secrets, or spending money.
