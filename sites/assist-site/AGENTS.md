# Agent instructions: shiva-assist-site

> **Monorepo note (7 Dec 2026):** this file comes from before this project moved into the
> `Shiva721254/shivacomputers` monorepo. Start with the root [AGENTS.md](../../AGENTS.md). Its branch, PR and
> authority rules replace any repository name, branch name, "do not commit/push/run tests" restriction or
> acceptance step below. The engineering rules and architecture notes below still apply.

Product website and read-only update API for Shiva Assist (`assist.shivacomputers.nl`). Part of the Shiva Computers programme SC-MASTER-002.

## Before you change anything

1. Confirm the repository identity: `git remote get-url origin` must be `ShivaComputers-nl/shiva-assist-site`; the branch is `master`.
2. Record `git rev-parse HEAD`, `git rev-parse 'HEAD^{tree}'` and `git status --short --branch`. Preserve uncommitted changes. Work only in the checkout your assignment names.
3. Read the current `SCOPE.json` and `OWNER_AUTHORIZATION.md` supplied by the owner. Only the exact `modify` and `create` paths there may change. Stop work on any path where the baseline drifts or the scope conflicts, and report it.
4. Read `HANDOFF.md` for the current state.

## Authority

Owner authorization is required for each kind of action and is never transferred between agents. Unless the current grant says otherwise, do **not** commit, push, open PRs, trigger CI, run builds or tests, install dependencies, deploy, change GitHub settings, or delete tracked files.

## Engineering rules

- PHP 8.2+ (8.5 target), native MVC, no runtime Composer packages, no database, no JavaScript, no cookies.
- English and Dutch stay in parity: every user-facing key exists in `translations/en.php` and `translations/nl.php`.
- Templates escape all output; no inline styles or scripts (the CSP blocks them).
- Methods: prefer at most 12 lines, never more than 15 body lines excluding comments and blanks (SC-STD-001).
- The release manifest and API contracts are defined in `docs/RELEASE-DISTRIBUTION.md`. Keep the three contract names distinct.
- Keep private infrastructure and internal tooling out of this public site, including its documentation.
