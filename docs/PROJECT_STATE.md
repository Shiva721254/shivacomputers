# Project State — Shiva721254/shivacomputers (Monorepo)

**Last verified:** 21 December 2026 (at `origin/develop` `aee6283`)

## 1. Branch and verified baseline

| Ref | Verified SHA | Notes |
|---|---|---|
| `origin/develop` | `aee6283cfc06c1d292c463d290d92bdcccf85532` | PR #53 (`feature/contact-form-mail-to`) merged |
| `origin/main` | `07b89f450aaf50fbb38ee067973d6867366b65c3` | Live VPS `shiva-web` stack built from this revision |
| Open PR #50 | `feature/rescue-os-network-jobs` → `develop` | `rescue-os: network check and SQLite job database (Stage C)` |

## 2. Monorepo areas and status

| Folder | What it is | Stack | Current status |
|---|---|---|---|
| `products/bookkeeping/` | **SC-BMS** (`boekhouding.shivacomputers.nl`) | PHP 8.2+ (STRATO 8.5), FastRoute MVC, MariaDB/PDO, Vue 3 + Vite + TS | **Active, live** on STRATO PowerWeb (real bookkeeping starts 1 Jan 2027). Nightly encrypted backup at 03:00. |
| `sites/vps-hosting/` | STRATO VPS hosting stack (`shiva-web`): Caddy + per-site Docker containers, deploy/rollback | Docker, Caddy, Bash | **Live** on STRATO VPS (serving `main-web` and `rescue-site` live, Assist preview, from `main` `07b89f4`, PHP 8.2, `MAIL_TO` override). |
| `sites/main-web/` | `shivacomputers.nl` bilingual PHP MVC site | PHP 8.2+, PHPUnit | **Live** via `sites/vps-hosting/` (`07b89f4`). Note: standalone `ShivaComputers-nl/shivacomputers-web` also has Draft PR #24 (repair-only redesign); hosting source-of-truth reconciliation is pending owner decision. |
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

- **Main website source-of-truth mismatch:** VPS `shiva-web` builds monorepo `sites/main-web` (`07b89f4`, PHP 8.2), while repair-only PR #24 lives in standalone `ShivaComputers-nl/shivacomputers-web` (rehearsal PHP 8.5). Requires owner decision on a pinned standalone-source deploy bridge vs. syncing into `sites/main-web/`.
- **VPS backups:** Local nightly encrypted archives run on VPS (last run 20 Dec 03:30), but off-host copy/restore proof is still open.
- **Go-live decisions:** Shiva Assist code signing & download page; SDM home-server install and dry-run delivery; Rescue OS Stage C PR #50 review.

## 5. Authorization boundaries

- **Agent allowed:** Branch off `develop`, implement scoped changes, run local tests, commit, push feature/docs branches, and open PRs into `develop`.
- **Owner-only (always ask first):** Merging `develop` → `main`, any production deploy (STRATO VPS or PowerWeb), deleting branches/data, rotating secrets, or spending money.
