# Shiva DevOps Manager (SDM)

A private, single-owner control plane that **observes** GitHub repositories, branches, pull requests and CI runs and groups them into internal projects. Phase 1 is read-only and runs on **synthetic data only**: no live GitHub connection, no repository writes, no AI services. Phase 2 adds local governance — milestones, requirements, tasks, exact programme proposals, human approval, immutable grants, policy previews, emergency stop, decisions, risks and handoffs — still with **no execution capability**: a grant only enables previews (`executionAllowed` is always `false`).

## Status (21 Dec 2026)
Phases 1 to 4 and PR #39 (`feature/sdm-delivery-retry-cancel`) are merged into `develop` of the `Shiva721254/shivacomputers` monorepo. The latest acceptance record is [docs/ACCEPTANCE-P04.md](docs/ACCEPTANCE-P04.md). GitHub writes and agent execution stay **off by default** (`GitHub:WriteMode=Off`, `Agent:Mode=None`). **Hosting update (21 Dec 2026):** The planned home server is retired; SDM deploys to the **STRATO Linux VPS** (`31.70.201.179`, Ubuntu 26.04, Docker) as an isolated Compose project (`sdm`) sharing nothing with `shiva-web` and reachable **only via SSH tunnel** (never exposed publicly on ports 80/443). Deployment package is in `deploy/` (see `docs/HOME-SERVER-RUNBOOK.md`). Next: STRATO VPS installation and first dry-run delivery. The phase descriptions below the stack table are kept as history. Agents: read the root [AGENTS.md](../AGENTS.md) first.

## Stack (actual versions used)
| Area | Version |
|---|---|
| .NET SDK / runtime | 10.0.115 / 10.0.15 (planned 10.0.404; see docs/DECISIONS.md D-08) |
| EF Core / Npgsql provider | 10.0.15 / 10.0.4 |
| PostgreSQL (verification) | 16.15 local isolated cluster (planned 18.7 in Docker; Docker unavailable — D-07) |
| Node / npm | 24.22.3 / 11.19.1 |
| Vue / vue-router / Pinia / Vite / TypeScript | 3.5.46 / 5.5.1 / 4.1.0 / 8.3.8 / 5.9.3 |
| Tests | xunit.v3 4.0.3 on Microsoft.Testing.Platform |

## Layout
```
src/Shiva.DevOps.Domain          entities and invariants, no dependencies
src/Shiva.DevOps.Application     use cases, ports (IGitHubObserver, stores, IGovernanceStore), authorization, governance services
src/Shiva.DevOps.Infrastructure  EF Core/PostgreSQL, stores, observers, Identity stores, migrations
src/Shiva.DevOps.Api             ASP.NET Core API + Identity endpoints + CLI + SPA host
src/Shiva.DevOps.Worker          durable synchronization worker
frontend/                        Vue 3 SPA (builds into src/Shiva.DevOps.Api/wwwroot, untracked)
tests/Shiva.DevOps.Tests         domain, architecture, persistence, observer, sync, recovery, auth, API and governance tests
infrastructure/                  isolated test PostgreSQL (compose + init script)
```

## Build and test
```bash
dotnet tool restore
dotnet restore --locked-mode
dotnet build -c Release
(cd frontend && npm ci && npm run typecheck && npm run build)
# tests need an isolated PostgreSQL; see docs/OPERATIONS.md for the environment variables
dotnet test --project tests/Shiva.DevOps.Tests
```

## Running locally (synthetic mode)
See docs/OPERATIONS.md. There is no registration and no built-in account: provision the owner with
`dotnet Shiva.DevOps.Api.dll provision-user <email> Owner` (password from `SDM_PROVISION_PASSWORD`). The session cookie is `Secure`, so the API must be served over HTTPS.

## Documents
AGENTS.md · HANDOFF.md · SECURITY.md · docs/ARCHITECTURE.md · docs/REQUIREMENTS.md · docs/DECISIONS.md · docs/THREAT-MODEL.md · docs/ACCEPTANCE.md · docs/PHASE-1-SCOPE.md · docs/PHASE-2-SCOPE.md · docs/GOVERNANCE-CONTRACTS.md · docs/OPERATIONS.md
