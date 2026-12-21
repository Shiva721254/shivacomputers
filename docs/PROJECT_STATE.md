# Project State — Shiva721254/shivacomputers (Monorepo)

**Last verified:** 21 December 2026 (at `origin/develop` `784cddc`, `origin/main` `2234378`, live VPS `main-web` `ext-7e1d7b0`)

## 1. Branch and verified baseline

| Ref | Verified SHA | Notes |
|---|---|---|
| `origin/develop` | `784cddc` | PR #50 (Rescue OS Stage C), PR #57–#61 merged |
| `origin/main` | `2234378` | PR #62 synced (WP-01 QA workflow + updated docs); live VPS `main-web` serves standalone repair-only `ext-7e1d7b0` |

## 2. Monorepo areas and status

| Folder | What it is | Stack | Current status |
|---|---|---|---|
| `products/bookkeeping/` | **SC-BMS** (`boekhouding.shivacomputers.nl`) | PHP 8.2+ (STRATO 8.5), FastRoute MVC, MariaDB/PDO, Vue 3 + Vite + TS | **Scheduled for separation (21 Dec 2026):** owner plans to move bookkeeping to a dedicated STRATO domain/project and remove it from this monorepo once ready. |
| `sites/vps-hosting/` | STRATO VPS hosting stack (`shiva-web`): Caddy + per-site Docker containers, deploy/rollback, backup verifier | Docker, Caddy, Bash, PowerShell | **Live** on STRATO VPS (`main-web` running standalone repair-only `ext-7e1d7b0` PHP 8.5, `90ddcf0`/`07b89f4` kept for rollback; `rescue-site` and `assist-site` preview running `07b89f4`). Live read-only backup restore verified 21 Dec 2026; weekly Windows Task `ShivaComputers-VPS-Backup-Verify` scheduled. |
| `sites/main-web/` | `shivacomputers.nl` bilingual PHP MVC site (monorepo copy) | PHP 8.5, PHPUnit | Live `shivacomputers.nl` now runs standalone repair-only `ShivaComputers-nl/shivacomputers-web` `main` (`7e1d7b0`, PHP 8.5, WCAG 2.2 AA fix included). |
| `sites/assist-site/` | `assist.shivacomputers.nl` + read-only `data/releases.json` API | PHP 8.2+, no DB, no JS | Active; preview on VPS `shiva-web`. |
| `sites/rescue-site/` | `rescue.shivacomputers.nl` product page | PHP | Live via `sites/vps-hosting/`. |
| `products/shiva-assist/` | **Shiva Assist** Windows diagnose-and-safe-repair app | C# / .NET 10, WPF, xUnit | Owner testing on second PC; unsigned (code signing undecided). |
| `products/rescue-os/` | **Shiva Rescue OS** read-only Linux diagnostics | C# / .NET 10, Avalonia, SQLite, shell | Stage C merged into `develop` (PR #50: network check + SQLite job DB); ready for Stage D / Release 1 ISO + VM disk-safety verification. |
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

- **Rescue OS Stage D / Release 1:** Run ISO build + automated VM disk-safety verification (`rescue-os-ci.yml` manual dispatch) on merged Stage C, and implement AVG/GDPR job retention policy (ADR-0014 follow-up).
- **Bookkeeping separation:** Migrate `products/bookkeeping/` to its new dedicated STRATO domain/repository when ready, then archive/remove from this monorepo.
- **Go-live decisions:** Shiva Assist code signing & download page; SDM home-server install and dry-run delivery.

## 5. Authorization boundaries

- **Agent allowed:** Branch off `develop`, implement scoped changes, run local tests, commit, push feature/docs branches, and open PRs into `develop`.
- **Owner-only (always ask first):** Merging `develop` → `main`, any production deploy (STRATO VPS or PowerWeb), deleting branches/data, rotating secrets, or spending money.
