# Acceptance record — SDM Phase 4 (GitHub delivery, operations readiness)

| | |
|---|---|
| Decision | **Accepted with findings** for Phase 4 (T00, F01–F08). Merge into `develop` after owner approval. |
| Reviewer | Claude (owner decision 1 Dec 2026: Claude performs acceptance; the owner approves every phase). |
| Date | 2 December 2026 |
| Candidate | Branch `feature/sdm-p04-delivery`; plan `docs/PHASE-4-PLAN.md` approved 2 Dec 2026 (no AI; push + PR, merge stays with the owner; home-server package, not deployed). |

## Verification performed
| Check | Result |
|---|---|
| `dotnet build -c Release` | Succeeded, 0 warnings, 0 errors |
| `dotnet test --project tests/Shiva.DevOps.Tests` (isolated PostgreSQL 16) | **367 / 367 passed**, two consecutive full runs |
| Frontend `npm test` (Vitest), `npm run typecheck`, `npm run build` | 7 / 7 passed; type-check and build succeed |
| `docker compose -f deploy/compose.yml config` | Valid |
| Scope review | No AI or paid service. The only GitHub REST write is `GitHubPullRequests.CreateAsync` (pinned by an architecture test); the only `git push` uses `--force-with-lease=<ref>:` (ref must not exist). No merge, update or delete calls. Everything stays off by default (`GitHub:WriteMode=Off`, `Agent:Mode=None`). |

## Plan items
| Ref | Status | Evidence |
|---|---|---|
| T00 parsed test results | Done | P04-T01…T02; TRX parsed (DTDs refused), counts in the candidate digest, reports never captured |
| F01 GitHub App write credentials | Done | P04-T03…T05; off by default; tokens down-scoped per repository to contents + pull_requests; broader tokens discarded; no redirects |
| F02 mirror sync | Done | P04-T06…T08; fetch-only bare mirrors, branches only, push URL disabled, token only in the environment |
| F03 prepared patch upload | Done | P04-T09…T11; owner + MFA + recent session, unified diffs only, append-only, audited |
| F04 delivery job | Done, see finding 1 | P04-T12…T15; deterministic commit checked blob by blob against the candidate; never overwrites a branch; stop and WriteMode=Off hold; PR reused or opened; `main`/`master`/`release/*` blocked by a check constraint |
| F05 delivery status | Done | API + Executions page (state, commit, PR link, waiting reason) |
| F06 deployment package | Done, see finding 2 | `deploy/` + `HOME-SERVER-RUNBOOK.md`; worker egress only via squid allowlist; non-root, read-only filesystem |
| F07 frontend tests | Done | 7 Vitest tests |
| F08 reviewer account | Done | P04-T16; `grant-membership` command, runbook, Account hint |

## Findings carried forward (not blocking)
1. **Plan deviation, deliberate:** deliveries push to the grant's approved target ref instead of a new `sdm/…` branch, because only the approved ref is authorized by the grant's policy. Recorded in `ARCHITECTURE.md` and the plan's progress line.
2. **Images not built.** Container registries are unreachable from the build workspace; Compose was validated. The first installation on the home server is the build test (stated in the runbook).
3. **No live GitHub test.** GitHub is simulated in tests (local git remotes, fake HTTP). The first real delivery should be a dry run on a throw-away repository with branch protection on `main`.
4. Delivery has no explicit owner "retry" or "cancel" button yet; a failed delivery can still be completed manually with the patch bundle.
5. Earlier residuals stay open: PostgreSQL 18.7 compatibility (D-07, D-18), `HANDOFF.md` limitations 1–9, workspace tests need Linux.
