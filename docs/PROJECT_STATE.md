# Project State — Shiva721254/shivacomputers (Monorepo)

**Last verified:** branches & live VPS on 30 December 2026 (`origin/develop` `ba0647c`, `origin/main` `6383d65`; STRATO VPS live & healthy: `main-web` `4a9e429`, `assist-site` `53d1741`, `rescue-site` `6383d65`, `unlock-api` healthy, `caddy` healthy, SDM `cb531cd` healthy)

## 1. Branch and verified baseline

| Ref | Verified SHA | Notes |
|---|---|---|
| `origin/develop` | `ba0647c` | Includes PRs #93–#121: SC-ARCH-002 complete, H01 brand identity, unified layout across all 3 sites, public Shiva Assist `0.1.2` + 22 KB auto-updating launcher, Mollie worldwide `unlock-api`, transparent pricing on all 3 sites, and Shiva Rescue OS Release 2 (Stages 1 & 2: read-only backup engine + Avalonia UI). |
| `origin/main` | `6383d65` | Release PRs through #120 merged; **live on STRATO VPS** (`main-web` `4a9e429`, `assist-site` `53d1741`, `rescue-site` `6383d65`, `unlock-api` live, `caddy` live; Disk 17% of 116G; SDM running `cb531cd`, sync `Succeeded`). |

## 2. Monorepo areas and status

| Folder | What it is | Stack | Current status |
|---|---|---|---|
| `sites/vps-hosting/` | STRATO VPS hosting stack (`shiva-web`): Caddy + per-site Docker containers + `unlock-api`, deploy/rollback, backup verifier | Docker, Caddy, Bash, PowerShell | **Live** on STRATO VPS (`main-web`, `assist-site`, `rescue-site`, `unlock-api`, `caddy` all healthy with TLS; weekly Windows Task `ShivaComputers-VPS-Backup-Verify` scheduled). |
| `sites/main-web/` | `shivacomputers.nl` bilingual PHP MVC site | PHP 8.5, PHPUnit | **Live** on STRATO VPS (`4a9e429`): H01 brand identity, unified layout, transparent service rates (incl. 21% VAT/btw), context-relevant `Download Shiva Assist (Free)` buttons, sticky `Pay online` CTA. |
| `sites/assist-site/` | `assist.shivacomputers.nl` + `/en/unlock` & `/nl/unlock` Mollie checkout + `data/releases.json` + `app-latest.json` | PHP 8.2+, no DB, no JS | **Live** on STRATO VPS (`53d1741`): H01 brand identity, 22 KB `ShivaAssistLauncher-0.1.1.exe` download + `ShivaAssist-0.1.2-win-x64.exe` auto-update feed, 3-plan Mollie checkout (One-time €19,00 / Monthly €4,95 / Yearly €39,00) with iDEAL, Visa & Mastercard icons. |
| `sites/rescue-site/` | `rescue.shivacomputers.nl` product & pricing page | PHP 8.5, PHPUnit | **Live** on STRATO VPS (`6383d65`): H01 brand identity, transparent service rates (`€30,00`–`€99,00` incl. 21% VAT/btw), Release 2 Stage 1 status active, 20/20 PHPUnit tests passing. |
| `products/shiva-assist/` | **Shiva Assist** Windows diagnose-and-safe-repair app + 22 KB auto-updating launcher + `ShivaAssist.UnlockApi` | C# / .NET 10, WPF, ASP.NET Core, xUnit | **Live & downloadable**: `ShivaAssistLauncher-0.1.1.exe` (`22,016` bytes) auto-downloads verified `ShivaAssist-0.1.2-win-x64.exe` (`62.2 MB`); in-app Mollie checkout + auto-polling offline ECDSA P-256 `SHIVA-1` unlock; `UnlockApi` running live on VPS (`/srv/web/config/unlock-api.env`, `mollieConfigured: true`, `signingConfigured: true`). Unsigned (Windows SmartScreen prompt until code-signed). |
| `products/rescue-os/` | **Shiva Rescue OS** read-only Linux diagnostics & verified backup | C# / .NET 10, Avalonia, SQLite, shell | Release 1 ISO (`0.2.1`, 900 MB) + VM disk-safety CI **PASS**; Release 2 Stage 1 (read-only SHA-256 backup engine, PR #118) + Stage 2 (Avalonia technician UI integration + 4 unit tests, PR #121) merged to `develop` with Linux CI **PASS**. |
| `products/usb-creator/` | **Shiva USB Creator** standalone technician USB flasher | C# / .NET 10, Win32 P/Invoke, xUnit | 100%-owned, zero-GPL, zero-NuGet Windows CLI (hybrid MBR + `SHA256SUMS` + read-back SHA-256 + `SHIVA-TOOLS` partition); 8/8 tests pass; published locally (`ShivaUsbCreator.exe`). |
| `infrastructure/` | **Shiva DevOps Manager (SDM)** private control plane | .NET 10 API + worker, EF Core/PostgreSQL, Vue 3 SPA | **Live & verified on STRATO VPS (`cb531cd`)** (`31.70.201.179`, 5/5 runtime containers up, SSH tunnel only, GitHub read-only sync `Succeeded`, daily `pg_dump` backups verified). |
| `engineering/` | Engineering notes, standards, historical evidence | Markdown / JSON | Reference archive (exclude from routine scans). |

## 3. Owner-approved business separation direction

- **ShivaComputers.nl:** Computer repair, maintenance, and support.
- **SannaSoft.com:** Software design and development (separate repository exception approved 16 Dec 2026).
- **ShivaComputers.org:** Central project information.
- **Bookkeeping:** Independent application (`shivaboekhouding.nl`, standalone `Shiva721254/boekhouding` .NET/PostgreSQL). Shared VPS for synthetic data only; move to dedicated VPS before real clients. Status, next steps and agent rules are in that repository (`HANDOVER.md`, `AGENTS.md`).
- **Infrastructure:** Separate operational concern.

*Note:* **SC-ARCH-002 consolidation (P00-B through P07) is complete**: all websites are live on the STRATO VPS, draft PR #87 and standalone `shiva-assist` PR #1 are closed, and all 5 duplicate standalone `ShivaComputers-nl/*` repositories are archived (read-only). See [docs/SC-ARCH-002-RECONCILIATION.md](SC-ARCH-002-RECONCILIATION.md).

## 4. Existing blockers and open gates

- **No engineering blockers.**
- **Owner-only operational items (when ready):**
  - Switch `/srv/web/config/unlock-api.env` to Mollie `live_...` API key once Mollie live profile is approved and verify one live checkout.
  - Optional Windows code-signing certificate for `ShivaAssistLauncher` / `ShivaAssist` to remove the Windows SmartScreen prompt.
  - **SDM (`infrastructure/`):** `cb531cd` is live and verified in read-only mode (`SDM_OBSERVER_MODE=GitHub`, `SDM_GITHUB_WRITE_MODE=Off`). Optional write-mode dry-run delivery is deferred until automated SDM PR deliveries are wanted.

## 5. Authorization boundaries

- **Agent allowed:** Branch off `develop`, implement scoped changes, run local tests, commit, push feature/docs branches, and open PRs into `develop`.
- **Owner-only (always ask first):** Merging `develop` → `main`, any production deploy (STRATO VPS or PowerWeb), deleting branches/data, rotating secrets, or spending money.

## Review-only Janaki Dental proxy integration — 25 December 2026

**Update 26 December 2026:** the integration was merged through PR #84 and released to `main` through PR #85. It stays off by default, and no activation on the VPS is recorded here. See [owner-gated runbook](../sites/vps-hosting/JANAKI-PREVIEW.md).
