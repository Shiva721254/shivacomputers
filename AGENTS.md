# AGENTS.md: handoff for AI coding agents (Gemini and others)

Last updated: 7 December 2026, at `develop` d6ac60d. This file is the starting point for any AI agent that
continues work in this monorepo. Read it fully before changing anything. Where an older file in a sub-folder
disagrees with this one, **this file wins** (see "Older instruction files" below).

## 1. Who decides what

- **Owner:** Lamichhane (GitHub `Shiva721254`), Shiva Computers, a KVK-registered ZZP in the Netherlands.
  The owner makes the business decisions and generally follows the agent's technical recommendation.
- **Agent:** you implement. Do the routine repo work yourself (branch, commit, push, open PRs into `develop`)
  so the owner can spend time on decisions. Batch a major piece of work into one PR rather than many tiny ones.
- **Ask the owner first, every time,** before: any deploy or anything that touches production (STRATO),
  merging `develop` into `main` (a release), deleting branches or data, rotating secrets, or spending money.
- When you need a decision, offer clear options with a recommendation (the owner prefers clickable choices
  where the tool allows it).
- Communication: professional and concise; explain the concept first, then the specifics, with examples.
  Give exact click-by-click steps when the owner must do something on Windows, STRATO or GitHub.

## 2. Repository layout

`Shiva721254/shivacomputers` is a **private** monorepo. Older standalone repos were imported with `git subtree`
and are no longer the place to work.

| Folder | What it is | Stack | Status |
|---|---|---|---|
| `products/bookkeeping/` | **SC-BMS**, bookkeeping app, live at boekhouding.shivacomputers.nl | PHP 8.2+ (STRATO runs 8.5), FastRoute MVC, MariaDB/MySQL via PDO, Vue 3 + Vite + TypeScript | **Active, live.** Real bookkeeping starts 1 Jan 2027 |
| `sites/main-web/` | shivacomputers.nl, bilingual PHP 8.2 MVC site | PHP, PHPUnit | Redesign on `main`/`develop`, not yet deployed (see its `docs/RELEASE-READINESS.md`) |
| `sites/assist-site/` | assist.shivacomputers.nl: product site + read-only update API (`data/releases.json`) | PHP 8.2+, no DB, no JS | Active; PR #29 pending |
| `sites/rescue-site/` | rescue.shivacomputers.nl, product page | PHP | Live as "in development" page |
| `sites/vps-hosting/` | Hosting of the three sites on the STRATO VPS: Caddy + one container per site, deploy/rollback commands | Docker, Caddy, Bash | Added 16 Dec 2026; sites move from STRATO webhosting to the VPS (owner decision 16 Dec) |
| `products/shiva-assist/` | **Shiva Assist**, Windows diagnose-and-safe-repair app | C# / .NET 10, WPF, xUnit | Owner testing on a second PC; unsigned |
| `products/rescue-os/` | **Shiva Rescue OS**, read-only diagnostics on Linux | C# / .NET 10, shell | **Paused** |
| `infrastructure/` | **Shiva DevOps Manager (SDM)**, private control plane | .NET 10 API + worker, EF Core/PostgreSQL, Vue 3 SPA | Active again (9 Dec 2026); not deployed |
| `engineering/` | Engineering notes, standards, evidence | Markdown | Reference |

Open the whole repo in VS Code with `shivacomputers.code-workspace`. The owner's local copy is
`C:\Users\shiva\Desktop\Project\ShivaComputers` (Windows). Keep everything for the business in this repo; a new
product goes in `products/<name>/`, a new site in `sites/<name>/`. Do not create new repositories. Exception (owner decision 16 Dec 2026): the SannaSoft studio site gets its own repository.

`shiva-nav/` (shared navigation menu) is copied into each of the three sites on purpose, because each site deploys
separately. When you change it, change all three copies.

## 3. Branches and pull requests (git-flow)

- `main`: what is released. `develop`: integration branch. Both are permanent.
- Every change: branch off `develop` (`feature/<short-name>`, `fix/<...>`, `docs/<...>`), open a PR **into
  `develop`**. Releases are PRs `develop` → `main`, only when the owner approves (examples: #19, #21, #24).
- `develop` shows as "behind" `main` only by release merge commits; that is normal.
- Commit messages name the area: `bookkeeping: add credit notes`, `assist-site: harden manifest`, `sdm: ...`.
- Before opening a PR, run the area's tests locally (section 5) and say in the PR what you ran and the real result.
  Never claim a test passed that you did not run.
- The owner deletes merged branches (agents could not). Branches still on GitHub that are already merged:
  `feature/bookkeeping-opening-invoices`, `feature/sdm-env-example`, `feature/sdm-health-page`.
- `local-work/assist-site`: old copy, do not merge. Its useful part (manifest hardening) is ported in PR #29;
  delete the branch after #29 merges.

## 4. CI (GitHub Actions)

Workflows live in the root `.github/workflows/`, one per project, each triggered only by changes in its folder.
Copies inside sub-folders' own `.github/` no longer run; they are kept for reference only.

| Workflow | Runs on | Checks |
|---|---|---|
| `bookkeeping-ci.yml` | push to main/develop, PRs | PHPUnit (unit + integration against MariaDB 11), SC-STD-001 checker, Vitest, `vue-tsc` + Vite build |
| `assist-site-ci.yml` | push to main, PRs | composer validate, PHP lint on 8.2-8.5, PHPUnit (incl. release manifest suite), `releases.json` parse |
| `main-web-tests.yml` | push to main, PRs | PHPUnit on PHP 8.2 |
| `shiva-assist-ci.yml` | push to main, PRs; manual "full" run | Translations check, Release build, xUnit. Full run (manual, costs Windows minutes): installer lab, x64/ARM64 publish, smoke scan, artifacts |
| `rescue-os-ci.yml` | push to main, PRs | .NET build (warnings = errors), tests, shellcheck |

`infrastructure/` (SDM) and `sites/rescue-site/` have **no CI workflow**; run their tests locally.
No workflow deploys anything, and none should: deploys stay manual and owner-run.

## 5. How to run tests locally

```bash
# SC-BMS backend (needs PHP 8.3 with pdo_mysql, sodium, zlib)
cd products/bookkeeping/backend && composer install
vendor/bin/phpunit --testsuite unit
php tools/check-standard.php src tests          # must print "SC-STD-001: OK"
# full suite incl. DB tests: set SCBMS_TEST_DSN / SCBMS_TEST_USER / SCBMS_TEST_PASSWORD to a MariaDB test DB

# SC-BMS frontend
cd products/bookkeeping/frontend && npm ci && npm test && npm run build

# SC-BMS whole app locally (Docker): see products/bookkeeping/docs/DEPLOY.md
cd products/bookkeeping && docker compose up -d --build

# Sites (each has its own composer.json, "composer test" = phpunit)
cd sites/assist-site && composer install && vendor/bin/phpunit
cd sites/main-web    && composer install && vendor/bin/phpunit
cd sites/rescue-site && composer install && vendor/bin/phpunit

# Shiva Assist (Windows only for the app; CI is the reference)
cd products/shiva-assist
python tools/check_translations.py
dotnet build ShivaAssist.slnx -c Release && dotnet test tests/ShivaAssist.Tests -c Release

# Rescue OS
cd products/rescue-os && dotnet build ShivaRescueOS.slnx && dotnet test ShivaRescueOS.slnx

# SDM (needs an isolated PostgreSQL; env vars in infrastructure/docs/OPERATIONS.md)
cd infrastructure && dotnet tool restore && dotnet restore --locked-mode && dotnet build -c Release
dotnet test --project tests/Shiva.DevOps.Tests
cd frontend && npm ci && npm test && npm run typecheck && npm run build
```

## 6. Conventions that apply everywhere

- **SC-STD-001 (mandatory for new or changed code):** method/function/closure bodies preferably ≤ 12 lines,
  hard limit 15 (blank and comment lines excluded); guard clauses; nesting ≤ 2; ≤ 4 parameters where practical;
  named constants; intention-revealing names (no `Manager`/`Helper`). No one-line tricks to stay under the limit.
  Do not mass-refactor untouched legacy code; leave it alone.
- **PHP:** `declare(strict_types=1)`, PSR-4 / PSR-12, interfaces prefixed `I` (`IJournalRepository`), layers
  Controller → Service → Repository, PDO prepared statements only.
- **C#:** .NET 10, `TreatWarningsAsErrors` (every analyzer warning breaks the build), no extra NuGet packages
  in Shiva Assist's product code.
- **Languages:** products and sites default to **English** with **Dutch** selectable (formal "u"). Every
  user-facing English text needs its Dutch translation in the same commit (sites: `translations/en.php` and
  `nl.php`; Shiva Assist: `Core/Localization/nl.json`, enforced by `tools/check_translations.py`).
- **Secrets:** never commit `.env`, keys, passwords, tokens or customer data. Commit an `.env.example`.
  GitHub secrets (e.g. `SHIVA_HASH_KEY`) are set only by the owner.
- Keep the repo tidy: remove obsolete files and folders rather than leaving old copies around.

## 7. Area notes (read the area's own docs before working there)

**SC-BMS (`products/bookkeeping/`)**: read `AGENTS.md`, `README.md`, `docs/DEPLOY.md` there. Accounting rules are
non-negotiable: money in integer cents, every entry balanced, gapless numbers per company, no deletes (corrections
by reversal), locked periods, audit log for every change, every query filtered by `company_id`. Dutch tax figures
per year live in `src/Rules/data/<year>.php`. Live release `scbms/releases/20261206-024059` (from main b6316cd);
rollback release `20261202-134640`. Encrypted nightly backup runs on STRATO at 03:00 and mails failures to the owner.
Deploy = owner runs `tools/deploy.ps1` on their PC; it refuses anything but the latest `main` unless `-AllowAnyBranch` (this guard is on `develop` and reaches `main` with the next release).

**assist-site**: no database, no JavaScript, no cookies, strict CSP (no inline styles/scripts), EN/NL parity.
Release manifest contract is in `docs/RELEASE-DISTRIBUTION.md`. Keep private infrastructure out of this public site.

**main-web**: read `HANDOFF.md` and `docs/RELEASE-READINESS.md`. The redesign is not deployed yet; STRATO deploy
safety and rollback are documented in `docs/STRATO-DEPLOYMENT-SAFETY.md`. Deploy script `tools/deploy.ps1` (owner-run).

**Shiva Assist**: read `HANDOFF.md` and `CLAUDE.md` there (architecture, finding contract, repair catalogue).
Rules that protect customers' PCs: detection is read-only; only allowlisted catalogue repairs change anything, after
explicit consent; never claim a fix without verification; "unknown" is never shown as healthy; no registry cleaners,
RAM boosters, automatic driver updates or fake health scores. Binaries are unsigned; code signing is not decided.

**SDM (`infrastructure/`)**: resumed 9 Dec 2026. Phases 1-4 are merged into `develop`; the latest status is
`docs/ACCEPTANCE-P04.md` (its `README.md` and `HANDOFF.md` still describe Phase 2 and are outdated). Hard rules:
GitHub writes off by default (`GitHub:WriteMode=Off`, `Agent:Mode=None`); the only GitHub write is creating a PR;
no merge/delete calls; schema changes only via EF migrations; every state-changing endpoint needs authorization,
CSRF and an audit event. Owner rule (2 Dec 2026): an SDM candidate is integrated only after an **independent**
reviewer accepts it; the implementing agent's self-review never counts.

**Rescue OS**: paused. When resumed: read `products/rescue-os/HANDOFF.md`, run tests, plan Release 1
(bootable USB + UI). Nothing may write to a customer disk.

## 8. Open items (7 December 2026)

For the agent:
1. **PR #29** `assist-site: port release manifest hardening` (`feature/assist-site-manifest-hardening` → `develop`):
   mergeable, waiting for the owner to merge. After merge, the branch and `local-work/assist-site` can be deleted.
2. **SDM delivery retry/cancel**: built on `feature/sdm-delivery-retry-cancel` (9 Dec 2026), waiting for an
   independent review. The owner resumed SDM work on 9 Dec 2026; next are the home-server install and a dry-run delivery.
3. `sites/main-web` redesign release and Shiva Assist go-live (signing, download page) wait on owner decisions.

For the owner (not for the agent):
- Check the first nightly SC-BMS backup e-mail (from 7 Dec).
- SC-BMS year-start checklist part C: a test with December figures.
- Delete the merged branches listed in section 3.
- Shiva Assist test on a second PC.

## 9. Older instruction files in sub-folders

Several sub-folders carry `AGENTS.md`, `CLAUDE.md` or `HANDOFF.md` from before the monorepo; each now starts with a "Monorepo note" pointing here. Their **engineering
rules and architecture notes still apply**. Their **repository names, branch names (`master`,
`codex/software-inventory`, local candidate branches), "do not commit/push/run tests" restrictions and
ChatGPT-acceptance steps describe earlier one-off assignments** and are superseded by sections 1 and 3 of this file.
If you are unsure whether a restriction still applies, ask the owner instead of guessing.
