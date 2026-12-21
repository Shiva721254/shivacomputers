# Project State — Shiva721254/shivacomputers (Monorepo)

**Last verified:** 21 December 2026 (at `origin/develop` `b76674d`, `origin/main` `08e5e7a`, live VPS `main-web` `ext-7e1d7b0`)

## 1. Branch and verified baseline

| Ref | Verified SHA | Notes |
|---|---|---|
| `origin/develop` | `b76674d` | PR #50 (Rescue OS Stage C), PR #57–#64 (WP-01/02/03, Rescue OS Stage D `jobs prune`) merged |
| `origin/main` | `08e5e7a` | PR #65 released (Rescue OS Stage C+D); live VPS `main-web` serves standalone repair-only `ext-7e1d7b0` |

## 2. Monorepo areas and status

| Folder | What it is | Stack | Current status |
|---|---|---|---|
| `products/bookkeeping/` | **SC-BMS** (`boekhouding.shivacomputers.nl`) | PHP 8.2+ (STRATO 8.5), FastRoute MVC, MariaDB/PDO, Vue 3 + Vite + TS | **Scheduled for separation (21 Dec 2026):** owner plans to move bookkeeping to a dedicated STRATO domain/project and remove it from this monorepo once ready. |
| `sites/vps-hosting/` | STRATO VPS hosting stack (`shiva-web`): Caddy + per-site Docker containers, deploy/rollback, backup verifier | Docker, Caddy, Bash, PowerShell | **Live** on STRATO VPS (`main-web` running standalone repair-only `ext-7e1d7b0` PHP 8.5, `90ddcf0`/`07b89f4` kept for rollback; `rescue-site` and `assist-site` preview running `07b89f4`). Live read-only backup restore verified 21 Dec 2026; weekly Windows Task `ShivaComputers-VPS-Backup-Verify` scheduled. |
| `sites/main-web/` | `shivacomputers.nl` bilingual PHP MVC site (monorepo copy) | PHP 8.5, PHPUnit | Live `shivacomputers.nl` now runs standalone repair-only `ShivaComputers-nl/shivacomputers-web` `main` (`7e1d7b0`, PHP 8.5, WCAG 2.2 AA fix included). |
| `sites/assist-site/` | `assist.shivacomputers.nl` + read-only `data/releases.json` API | PHP 8.2+, no DB, no JS | Preview on VPS `shiva-web`; `data/releases.json` intentionally empty while Shiva Assist is internal-only. |
| `sites/rescue-site/` | `rescue.shivacomputers.nl` product page | PHP | Live via `sites/vps-hosting/`. |
| `products/shiva-assist/` | **Shiva Assist** Windows diagnose-and-safe-repair app | C# / .NET 10, WPF, xUnit | **Internal technician-only tool (21 Dec 2026 decision):** unsigned, run by owner during on-site/remote repairs; public download & code signing deferred. |
| `products/rescue-os/` | **Shiva Rescue OS** read-only Linux diagnostics | C# / .NET 10, Avalonia, SQLite, shell | Stage C + D (`jobs prune` AVG/GDPR retention) released to `main` (`08e5e7a`); ISO build + VM disk-safety CI PASS (run `50831834410`). |
| `infrastructure/` | **Shiva DevOps Manager (SDM)** private control plane | .NET 10 API + worker, EF Core/PostgreSQL, Vue 3 SPA | Phases 1–4 + PR #39 (`feature/sdm-delivery-retry-cancel`) merged; target host updated to **STRATO VPS** (`31.70.201.179`, isolated Compose project `sdm`, SSH tunnel only; not yet installed). |
| `engineering/` | Engineering notes, standards, historical evidence | Markdown / JSON | Reference archive (exclude from routine scans). |

## 3. Owner-approved business separation direction

- **ShivaComputers.nl:** Computer repair, maintenance, and support.
- **SannaSoft.com:** Software design and development (separate repository exception approved 16 Dec 2026).
- **ShivaComputers.org:** Central project information.
- **Bookkeeping:** Independent application (`shivaboekhouding.nl`, standalone `Shiva721254/boekhouding` .NET/PostgreSQL). Shared VPS for synthetic data only; move to dedicated VPS before real clients.
- **Infrastructure:** Separate operational concern.

*Note:* Source code in `sites/main-web/` still reflects the combined site; repair-only integration is staged in standalone `ShivaComputers-nl/shivacomputers-web` Draft PR #24 pending the owner's deployment source-of-truth decision.

## 4. Existing blockers and open gates

- **Rescue OS Release 1 ISO:** Trigger one `build_iso=true` CI run on `main` (`08e5e7a`) to include `jobs prune` in the downloadable ISO artifact, then flash a test USB stick.
- **Bookkeeping separation:** Standalone PR #34 merged into `develop`; optional shared-proxy preview integration proposed in this branch. See `sites/vps-hosting/BOOKKEEPING-PREVIEW.md`. No live changes. Legacy `products/bookkeeping/` remains untouched pending owner-authorized archive/removal.
- **SDM go-live:** Install SDM on the STRATO VPS (`31.70.201.179`, isolated Compose project `sdm`, SSH tunnel only) and run first dry-run delivery.

## 5. Authorization boundaries

- **Agent allowed:** Branch off `develop`, implement scoped changes, run local tests, commit, push feature/docs branches, and open PRs into `develop`.
- **Owner-only (always ask first):** Merging `develop` → `main`, any production deploy (STRATO VPS or PowerWeb), deleting branches/data, rotating secrets, or spending money.
