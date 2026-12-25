# AGENTS.md — Shiva Computers Monorepo Instructions

Starting point for all AI coding agents (Antigravity/Gemini via `GEMINI.md`, Claude Code via `CLAUDE.md`, Copilot via `.github/copilot-instructions.md`, Codex). Where an older instruction file in a sub-folder disagrees with this file, **this file wins** (see Section 1).

## 1. Governance and authorization

- **Owner:** Shiva Lamichhane (`Shiva721254`), Shiva Computers (KVK-registered ZZP, Netherlands). The owner makes business decisions and generally follows technical recommendations.
- **Agent role:** Implement and handle routine Git work (branch off `develop`, commit, push, open PRs into `develop`). Batch major work into one PR rather than many small ones.
- **Always ask the owner first before:** any deploy or action touching production (STRATO VPS or PowerWeb), merging `develop` into `main` (release), deleting branches or data, rotating secrets, or spending money.
- **Communication:** Professional and concise; explain concept first, then specifics with examples. Offer clear options with a recommendation (clickable choices where supported) and click-by-click steps for manual Windows, STRATO, or GitHub actions.
- **Older sub-folder instruction files:** Sub-folders carry legacy `AGENTS.md`, `CLAUDE.md`, or `HANDOFF.md` files from before monorepo import. Their **engineering rules and architecture notes still apply**, while their old repository names, branch names (`master`, `codex/*`), "do not commit/push/run tests" restrictions, and one-off ChatGPT-acceptance rules are superseded by this file. If unsure, ask the owner.

## 2. Current project entry point

Read **only** these three files first on every task:
1. This file (`AGENTS.md`).
2. [docs/PROJECT_STATE.md](docs/PROJECT_STATE.md) — current branch baselines, monorepo area statuses, live VPS state, and blockers.
3. [docs/NEXT_TASKS.md](docs/NEXT_TASKS.md) — active backlog and owner-gated items.

Load additional documentation **only for the area you are working in**:

| Area / Topic | Authoritative reference |
|---|---|
| Resource optimization (`SC-STD-003`) | [docs/standards/SC-STD-003.md](docs/standards/SC-STD-003.md) |
| CI matrix & local test commands | [docs/VERIFICATION.md](docs/VERIFICATION.md) |
| Decisions & governance log | [docs/DECISIONS.md](docs/DECISIONS.md) |
| **Bookkeeping** (separate repository `Shiva721254/boekhouding`) | Not in this repository. Open that repository and follow its `AGENTS.md`. Only the proxy integration is here: `sites/vps-hosting/BOOKKEEPING-PREVIEW.md` |
| **Main site** (`sites/main-web/`) | `sites/main-web/HANDOFF.md`, `docs/RELEASE-READINESS.md`, `docs/STRATO-DEPLOYMENT-SAFETY.md` |
| **Assist site** (`sites/assist-site/`) | `sites/assist-site/docs/RELEASE-DISTRIBUTION.md` |
| **VPS hosting** (`sites/vps-hosting/`) | **Mandatory before any VPS/site-hosting change:** inspect `sites/vps-hosting/` |
| **Shiva Assist** (`products/shiva-assist/`) | `products/shiva-assist/HANDOFF.md`, `CLAUDE.md` |
| **Rescue OS** (`products/rescue-os/`) | `products/rescue-os/HANDOFF.md` |
| **SDM** (`infrastructure/`) | `infrastructure/docs/ACCEPTANCE-P04.md`, `docs/OPERATIONS.md` |

- **Monorepo placement:** Keep business projects in this repo (`products/<name>/`, `sites/<name>/`). Do not create new repositories (owner exception 16 Dec 2026: SannaSoft studio gets its own repository). Open in VS Code via `shivacomputers.code-workspace`.
- **Shared nav (`shiva-nav/`):** Intentionally copied into `sites/main-web/`, `sites/assist-site/`, and `sites/rescue-site/` because each deploys separately. Update all three copies together.

## 3. Mandatory engineering standards (`SC-STD-001`)

Every new or modified code change MUST comply with **`SC-STD-001`**:

- **Method & callable length:** Preferred target **10** physical body lines; existing preferred threshold **12**; absolute maximum **15** physical body lines (excluding blank lines, comment-only lines, and outer signature/braces). Applies to methods, functions, closures, and tests. No one-line compression tricks. Do not mass-refactor untouched legacy code.
- **Design:** SOLID, DRY, SRP, KISS, YAGNI, separation of concerns, dependency injection, strong typing, guard clauses, nesting ≤ 2, ≤ 4 parameters where practical, named constants, domain-intent names (no generic `Manager`/`Helper`).
- **PHP:** `declare(strict_types=1)`, PSR-4/PSR-12, `I`-prefixed interfaces (`IJournalRepository`), `Controller → Service → Repository`, PDO prepared statements only.
- **C#:** .NET 10, `TreatWarningsAsErrors`, no extra NuGet packages in Shiva Assist product code.
- **Languages:** Default **English** with **Dutch** selectable (formal "u"). Every user-facing English string requires its Dutch translation in the same commit (`translations/en.php` + `nl.php`; Shiva Assist `Core/Localization/nl.json`, checked by `tools/check_translations.py`).
- **Secrets & hygiene:** Never commit `.env`, keys, passwords, tokens, or customer data; commit `.env.example`. Remove obsolete files rather than leaving copies around.

### Non-negotiable area guardrails

- **VPS hosting (`sites/vps-hosting/`):** The owner runs every server command. Never run plain `site-deploy main-web` without the pin file `sources/main-web.env`: it would replace the live standalone site with the older combined one.
- **assist-site (`sites/assist-site/`):** No DB, no JS, no cookies, strict CSP (no inline styles/scripts), EN/NL parity, no private infrastructure details.
- **Shiva Assist (`products/shiva-assist/`):** Read-only detection; only allowlisted catalogue repairs after explicit consent; never claim a fix without verification; "unknown" never shown as healthy; no registry cleaners, RAM boosters, auto driver updates, or fake health scores.
- **Rescue OS (`products/rescue-os/`):** Never write to a customer disk.
- **SDM (`infrastructure/`):** `GitHub:WriteMode=Off`, `Agent:Mode=None` by default; only GitHub write is creating a PR (no merge/delete); schema changes via EF migrations only; state-changing endpoints require authorization, CSRF, and audit events. **Owner rule (2 Dec 2026):** SDM candidates integrate only after an **independent** reviewer accepts them.

## 4. Resource optimization (`SC-STD-003`)

Follow [docs/standards/SC-STD-003.md](docs/standards/SC-STD-003.md):

- Read only task-relevant files; never scan the full monorepo automatically.
- Avoid re-reading unchanged files; reuse verified evidence when still valid.
- Prefer targeted inspection (`git status --short`, `git diff --stat`, `git diff --name-only`, `git log -5 --oneline`, `rg`). Exclude `vendor/`, `node_modules/`, `bin/`, `obj/`, build outputs, and `engineering/` archives unless specifically needed.
- Use lightweight models for routine edits and stronger reasoning for complex or security-sensitive work. Checkpoint cleanly if approaching resource limits.

## 5. Implementation workflow

1. Read `AGENTS.md`, `docs/PROJECT_STATE.md`, and `docs/NEXT_TASKS.md`.
2. Confirm the authorized task, target area, and scope.
3. Inspect only the relevant area docs and source files.
4. Implement the smallest complete, `SC-STD-001`-compliant solution.
5. Run targeted tests during iteration and the area's mandatory checks before opening a PR.
6. Fix failures without weakening security or tests.
7. Update `docs/PROJECT_STATE.md` / `docs/NEXT_TASKS.md` when state changes.
8. Report concise results.

## 6. Security and verification

See [docs/VERIFICATION.md](docs/VERIFICATION.md) for the CI matrix and exact local test commands for every project. Run the affected area's tests locally before opening a PR and report what you actually ran and the real result. Never claim an unexecuted test passed. `infrastructure/` (SDM) and `sites/rescue-site/` have no CI workflow — always run their tests locally.

## 7. Git and release restrictions

- **Branches:** `main` (released) and `develop` (integration) are permanent. Branch off `develop` (`feature/<name>`, `fix/<name>`, `docs/<name>`) and open PRs into `develop`. Releases (`develop` → `main`) require owner approval.
- **Commit style:** Prefix with area (`bookkeeping: ...`, `assist-site: ...`, `sdm: ...`, `docs: ...`).
- **Prohibited without owner approval:** destructive Git commands (`reset`, `clean`, `rebase`, force-push), merging to `main`, deleting branches, production deploys (no workflow deploys; deploys stay manual and owner-run), rotating secrets, or paid services.

## 8. Reporting and handover

Return a concise report with: starting/result SHA, modified/created files, tests run and real results (plus unrun checks disclosed honestly), PR URL, open blockers/decisions, and next recommended action.
