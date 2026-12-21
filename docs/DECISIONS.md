# Decisions and Governance Log — Shiva721254/shivacomputers

Concise record of owner-approved architectural, business, and governance decisions across the monorepo.

| Date / ID | Decision | Details |
|---|---|---|
| **2 Dec 2026** (SDM Review Rule) | Mandatory independent review for SDM | An `infrastructure/` (SDM) candidate is integrated only after an **independent** reviewer accepts it; the implementing agent's self-review never counts. |
| **16 Dec 2026** (VPS Site Hosting) | Move websites from STRATO webhosting to STRATO VPS | Added `sites/vps-hosting/` (Caddy + one Docker container per site, deploy/rollback scripts). SC-BMS (`boekhouding.shivacomputers.nl`) and mail remain on STRATO PowerWeb. |
| **16 Dec 2026** (SannaSoft Repo Exception) | Separate repository for SannaSoft studio | Exception to the monorepo-only rule: the SannaSoft studio site gets its own repository. |
| **Owner Business Separation** | Five-way brand & concern separation | `ShivaComputers.nl` (computer repair, maintenance, support), `SannaSoft.com` (software design & development), `ShivaComputers.org` (central project info), Bookkeeping (independent app), Infrastructure (separate operational concern). |
| **21 Dec 2026** (`SC-STD-003` Rollout) | Adopt `SC-STD-003` across monorepo | Reconciled root `AGENTS.md` to a task-focused reading strategy; added `CLAUDE.md`, `.github/copilot-instructions.md`, `docs/standards/SC-STD-003.md`, `docs/PROJECT_STATE.md`, `docs/NEXT_TASKS.md`, `docs/DECISIONS.md`, and `docs/VERIFICATION.md` (alongside existing `GEMINI.md`). |
| **Monorepo Sub-folder Rule** | Root `AGENTS.md` overrides legacy sub-folder workflow rules | Legacy `AGENTS.md`/`CLAUDE.md`/`HANDOFF.md` inside sub-folders retain their engineering/architecture rules, while old repo names, branch names, and one-off assignment restrictions are superseded by root `AGENTS.md`. |
| **21 Dec 2026** (Shiva Assist Internal Mode) | Keep Shiva Assist internal (technician-only) for Phase 1 | Run Shiva Assist unsigned exclusively by the owner during on-site and remote client repairs (€0/year). Defer paid code-signing certificate and public self-service download on `assist.shivacomputers.nl` (`releases.json` stays empty) until public demand justifies signing. |
| **21 Dec 2026** (SDM Hosting — STRATO VPS) | Replace planned home server with STRATO VPS for SDM | No home server will be provisioned; SDM deploys to the STRATO Linux VPS (`31.70.201.179`, Ubuntu 26.04, Docker) as an isolated Compose project (`sdm`) sharing nothing with `shiva-web` and reachable **only via SSH tunnel** (never exposed on public ports 80/443). |
| **22 Dec 2026** (Bookkeeping Separation) | Remove legacy PHP `products/bookkeeping/` from monorepo | Active bookkeeping lives in the dedicated standalone repository `Shiva721254/boekhouding` (.NET `Boekhouding.slnx`) for its own STRATO domain; removed `products/bookkeeping/` and `bookkeeping-ci.yml` from this monorepo (full history preserved in Git). |
