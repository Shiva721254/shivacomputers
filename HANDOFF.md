# Handoff — SDM-P01 rev 1.1

## State
- Branch `feature/sdm-p01-foundation` (local only; nothing pushed).
- Candidate identity (commit/tree) is recorded in the evidence package `manifest.json`, not here, because this file is part of the commit.
- All 40 acceptance scenarios are dispositioned in the evidence package (`ACCEPTANCE-SCENARIOS.json`).
- **Independent ChatGPT acceptance: pending.** GitHub publication is blocked until it is recorded.

## Known limitations and deviations
1. PostgreSQL 16.15 local cluster used for verification instead of 18.7 in Docker (Docker/Docker Hub unavailable). `infrastructure/compose.test.yml` is written but not executed.
2. .NET SDK 10.0.115 (distribution package) instead of 10.0.404.
3. Browser verification ran in headless Chromium (Playwright) with an emulated 390px mobile viewport, not a physical device.
4. No CI: all evidence is local (no GitHub Actions authorized).
5. The real GitHub adapter is fixture-tested only; no live GitHub verification exists.

## Defects found and fixed during verification
- Worker ID truncation overflow; MFA setup security-stamp rotation logged the user out.
- Browser pass: mobile header grid overflow (Menu button off-screen), invalid `pattern` regex under Chrome `v` flag, unreadable hover/selected state on secondary buttons, favicon probe noise.

## Continuation checkpoint
Next milestone: **SDM-P02 — planning only.** Inputs: this handoff, the evidence package and ChatGPT's acceptance outcome. Do not implement Phase 2 until an approved SDM-P02 package exists.
