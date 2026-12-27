# Project State — Shiva721254/shivacomputers (Monorepo)

**Last verified:** branches & live VPS on 28 December 2026 (`origin/develop` `59d88cd`, `origin/main` `8f79001`; STRATO VPS live & healthy on `8f79001` for `main-web`, `assist-site`, `rescue-site`; SDM live on `cb531cd`)

## 1. Branch and verified baseline

| Ref | Verified SHA | Notes |
|---|---|---|
| `origin/develop` | `59d88cd` | PR #50, #57–#82, #84, #86, #88–#91 merged (SC-ARCH-002 P01–P05 complete) |
| `origin/main` | `8f79001` | Release PRs #76, #78, #83, #85 & #92 merged; **live on STRATO VPS** (`main-web`, `assist-site`, and `rescue-site` all running `8f79001`, healthy; Disk 17% of 116G; SDM running `cb531cd`, sync `Succeeded`) |

## 2. Monorepo areas and status

| Folder | What it is | Stack | Current status |
|---|---|---|---|
| `sites/vps-hosting/` | STRATO VPS hosting stack (`shiva-web`): Caddy + per-site Docker containers, deploy/rollback, backup verifier | Docker, Caddy, Bash, PowerShell | **Live** on STRATO VPS (`main-web`, `assist-site`, `rescue-site` all live with TLS; `preview-*` subdomains retired; weekly Windows Task `ShivaComputers-VPS-Backup-Verify` scheduled). |
| `sites/main-web/` | `shivacomputers.nl` bilingual PHP MVC site (monorepo copy) | PHP 8.5, PHPUnit | Live `shivacomputers.nl` runs standalone repair-only `ShivaComputers-nl/shivacomputers-web` `main` (PHP 8.5, WCAG 2.2 AA clean). |
| `sites/assist-site/` | `assist.shivacomputers.nl` + read-only `data/releases.json` API | PHP 8.2+, no DB, no JS | **Live** on STRATO VPS (`2317d98`, EN/NL internal technician-only notice, `releases.json` intentionally empty). |
| `sites/rescue-site/` | `rescue.shivacomputers.nl` product page | PHP | **Live** via `sites/vps-hosting/`. |
| `products/shiva-assist/` | **Shiva Assist** Windows diagnose-and-safe-repair app | C# / .NET 10, WPF, xUnit | **Internal technician-only tool (21 Dec 2026 decision):** unsigned, `win-x64` single-file `.exe` + `SHA256SUMS` published locally for technician USB. |
| `products/rescue-os/` | **Shiva Rescue OS** read-only Linux diagnostics | C# / .NET 10, Avalonia, SQLite, shell | Stage C + D (`jobs prune`) on `main`; Release 1 ISO (`0.2.1`, 900 MB) + VM disk-safety CI **PASS** (`run 50861412811`), downloaded & SHA-256 verified locally. |
| `products/usb-creator/` | **Shiva USB Creator** standalone technician USB flasher | C# / .NET 10, Win32 P/Invoke, xUnit | 100%-owned, zero-GPL, zero-NuGet Windows CLI (hybrid MBR + `SHA256SUMS` + read-back SHA-256 + `SHIVA-TOOLS` partition); 8/8 tests pass; published locally (`ShivaUsbCreator.exe`). |
| `infrastructure/` | **Shiva DevOps Manager (SDM)** private control plane | .NET 10 API + worker, EF Core/PostgreSQL, Vue 3 SPA | **Live & verified on STRATO VPS (`cb531cd`)** (`31.70.201.179`, 5/5 runtime containers up, SSH tunnel only, GitHub read-only sync `Succeeded`, daily `pg_dump` backups verified). |
| `engineering/` | Engineering notes, standards, historical evidence | Markdown / JSON | Reference archive (exclude from routine scans). |

## 3. Owner-approved business separation direction

- **ShivaComputers.nl:** Computer repair, maintenance, and support.
- **SannaSoft.com:** Software design and development (separate repository exception approved 16 Dec 2026).
- **ShivaComputers.org:** Central project information.
- **Bookkeeping:** Independent application (`shivaboekhouding.nl`, standalone `Shiva721254/boekhouding` .NET/PostgreSQL). Shared VPS for synthetic data only; move to dedicated VPS before real clients. Status, next steps and agent rules are in that repository (`HANDOVER.md`, `AGENTS.md`).
- **Infrastructure:** Separate operational concern.

*Note:* SC-ARCH-002 **P01–P06 are complete and live**: `sites/main-web/`, `sites/assist-site/`, and `sites/rescue-site/` are all reconciled, merged through `main` (`8f79001`, PR #92), and running healthy on the STRATO VPS (verified via `site.ps1 status` on 28 December 2026). See [docs/SC-ARCH-002-RECONCILIATION.md](SC-ARCH-002-RECONCILIATION.md). Only owner-gated P07 (off-device backup copy + standalone repository archival) remains.

## 4. Existing blockers and open gates

- **Physical hardware USB test (when USB stick + 2nd PC available):** Run `ShivaUsbCreator.exe` to flash `shiva-rescue-os-0.2.1-amd64.iso` and create the `SHIVA-TOOLS` partition (`ShivaAssist.exe`), then verify real-hardware boot & diagnostics.
- **SDM (`infrastructure/`):** `cb531cd` is live and verified on STRATO VPS in read-only mode (`SDM_OBSERVER_MODE=GitHub`, `SDM_GITHUB_WRITE_MODE=Off`). Optional dry-run delivery is deferred until automated SDM PR deliveries are wanted.

## 5. Authorization boundaries

- **Agent allowed:** Branch off `develop`, implement scoped changes, run local tests, commit, push feature/docs branches, and open PRs into `develop`.
- **Owner-only (always ask first):** Merging `develop` → `main`, any production deploy (STRATO VPS or PowerWeb), deleting branches/data, rotating secrets, or spending money.

## Review-only Janaki Dental proxy integration — 25 December 2026

**Update 26 December 2026:** the integration was merged through PR #84 and released to `main` through PR #85. It stays off by default, and no activation on the VPS is recorded here. The text below describes the state before those merges.

Owner approved an isolated branch from develop `d61d5cbfcb205cb567e68430c157cf44c4754252` for the opt-in Janaki Dental restricted synthetic preview Caddy integration. Read-only live inventory verified the existing source checkout at `cb531cd`; the app remains in `Shiva721254/janaki-dental`. The proposed dedicated external internal-only edge, dedicated credentials and protected route are off by default. Added isolated stub integration/rollback regression checks and [owner-gated runbook](../sites/vps-hosting/JANAKI-PREVIEW.md). No merge, live modification, DNS activation or production approval; actual Janaki image, current exact CI and release/operational gates remain separately required.
