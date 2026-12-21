# SC-STD-003 — AI Resource Optimization Standard

**Status:** Approved (adopted across `Shiva721254/shivacomputers` following pilot `SC-STD-003-INT-001` in `ShivaComputers-nl/shivacomputers-web`)  
**Owner:** Shiva Lamichhane  
**Applies to:** AI coding agents (Antigravity/Gemini, Codex, Claude Code, GitHub Copilot, and compatible assistants)

## 1. Purpose

Establish a token-efficient, implementation-first engineering workflow that minimizes unnecessary context loading, repetitive repository inspection, duplicate documentation, and redundant verification while preserving `SC-STD-001`, security controls, and manual release gates.

## 2. Context management

- Read `AGENTS.md`, `docs/PROJECT_STATE.md`, and `docs/NEXT_TASKS.md` first.
- Identify the authorized task and target project folder before opening source or area documentation.
- Inspect only relevant source files and direct dependencies.
- Load area-specific docs only when working in that area (for example, `products/bookkeeping/AGENTS.md` or `sites/vps-hosting/`).
- Do not automatically scan the entire monorepo.
- Avoid repeatedly reading unchanged files within the same session.
- Reuse previously verified evidence when the underlying baseline has not changed.

## 3. Repository inspection

Prefer targeted, low-output commands:

- `git status --short`
- `git diff --stat`
- `git diff --name-only`
- `git log -5 --oneline`
- `git diff <last-verified-baseline>`
- `rg` for targeted source searches

Exclude `vendor/`, `node_modules/`, `bin/`, `obj/`, generated files, binaries, build outputs, and `engineering/` archives from routine inspection. Never perform destructive Git operations (`reset`, `clean`, `rebase`, `stash`, force-push) without explicit owner approval.

## 4. Implementation-first workflow

1. Read `AGENTS.md`, `docs/PROJECT_STATE.md`, and `docs/NEXT_TASKS.md`.
2. Confirm the authorized task and target area.
3. Inspect only relevant files.
4. Implement the smallest complete, `SC-STD-001`-compliant solution.
5. Run required verification.
6. Resolve failures without weakening security or test coverage.
7. Update `docs/PROJECT_STATE.md` / `docs/NEXT_TASKS.md` when state changes.
8. Report concise results.

Avoid redundant planning phases when approved requirements are already available.

## 5. Testing and verification efficiency

- Run targeted verification (single test file or filtered suite) during routine iteration where permitted.
- Run the affected area's full mandatory checks (see `docs/VERIFICATION.md`) before opening a PR.
- Never weaken mandatory security or release gates.
- Never claim that unexecuted tests passed; disclose skipped or unrun checks explicitly.

## 6. Documentation hygiene

- Keep routine documentation concise and scannable.
- Maintain one authoritative source per category:
  - Agent instructions: `AGENTS.md` (with thin pointers in `GEMINI.md`, `CLAUDE.md`, and `.github/copilot-instructions.md`).
  - Current state: `docs/PROJECT_STATE.md`.
  - Actionable backlog: `docs/NEXT_TASKS.md`.
  - Decisions & governance: `docs/DECISIONS.md`.
  - CI matrix & local test commands: `docs/VERIFICATION.md`.
- Move historical context out of routinely loaded instructions rather than deleting provenance.
- Link to existing area specs instead of duplicating them.

## 7. Model and resource selection

- Where supported, use lightweight models for routine edits and straightforward docs/test updates.
- Reserve stronger reasoning models for complex architecture, accounting/concurrency logic, security-sensitive changes, and independent reviews.
- When context or rate limits approach, save a safe checkpoint and concise handover rather than restarting.

## 8. Non-override clause

`SC-STD-003` optimizes workflow efficiency only. It never weakens `SC-STD-001`, area safety invariants, independent review requirements (such as SDM), or manual production release authorization.
