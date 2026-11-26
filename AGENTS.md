# Instructions for AI agents working in this repository

Roles: the owner decides; ChatGPT plans and performs independent acceptance; Claude implements. Self-review is never independent acceptance.

## Hard boundaries (Phase 1)
- No live GitHub calls from code or tests. `GitHubObserver` is the real read-only adapter and is **never registered by DI**; it is tested only with HTTP fixtures.
- No GitHub writes of any kind, no GitHub Actions workflows, no automatic merge.
- No paid AI APIs, no real GitHub App credentials, no hosting/DNS, no home-server or production deployment.
- No credentials, MFA seeds, recovery codes, cookies or tokens in the repository, logs or evidence. Test credentials are generated per run and kept outside the repo.
- No `docker system prune`, `docker volume prune` or `git clean -fdx`.
- Stay inside the approved path list (SDM-P01-PATHS plus EF migrations). New files require a scope change.
- No Phase 2 work without an approved SDM-P02 package.

## Working rules
- Keep the dependency direction Domain ← Application ← Infrastructure ← Api/Worker; ArchitectureTests enforce it.
- Database changes only through EF migrations; the runtime role `sdm_app` must never own or alter schema.
- Every state-changing endpoint needs authorization policy, CSRF validation and an audit event.
- Use central package management and locked restore; pin exact versions; record changes in docs/DECISIONS.md.
- Never fabricate test results. Report actual counts and exit codes.
