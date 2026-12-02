# Acceptance record — SDM Phase 3 (contained execution)

| | |
|---|---|
| Decision | **Accepted with findings** for Phase 3 (F01–F08). Merge into `develop` after owner approval. |
| Reviewer | Claude (owner decision 1 Dec 2026: Claude performs acceptance; the owner approves every phase). |
| Date | 2 December 2026 |
| Candidate | Branch `feature/sdm-p03-execution` (draft PR #17), plan `docs/PHASE-3-PLAN.md` approved 1 Dec 2026. |

## Verification performed
| Check | Result |
|---|---|
| `dotnet build -c Release` (SDK 10.0.115) | Succeeded, 0 warnings, 0 errors |
| `dotnet test --project tests/Shiva.DevOps.Tests` (isolated PostgreSQL 16) | **351 / 351 passed**, two consecutive full runs (≈ 2 min 53 s each); no flaky failure (T00 fix holds) |
| Frontend `npm run build` and `npm run typecheck` (vue-tsc + Vite) | Succeeded |
| Scope review against the plan's out-of-scope list | No GitHub write path (the only outbound client is the Phase 1 read-only observer, still unregistered); no AI or paid API; the only process launch is `SandboxProcess` with allowlisted commands; integration output is a downloadable patch only |

## Plan items
| Ref | Status | Evidence |
|---|---|---|
| T00 flaky restore test | Done | Test polls until a backend is terminated; 2 clean full runs |
| F01 execution requests | Done | P03-T01…T06; full policy evaluation in one serializable transaction; one active execution per task (service + partial unique index) |
| F02 runner | Done | P03-T07…T10; `SKIP LOCKED` claim, fenced lease, heartbeat re-checks stop/epoch/revocation/expiry; stale runner refused |
| F03 isolated workspace | Done, see finding 1 | P03-T11…T15; exact baseline, tree verified, origin removed, scrubbed env, timeout kills process tree, disk limit, deleted on dispose |
| F04 agent port | Done | P03-T16…T18; deterministic scripted agent; `Agent:Mode` None (default) or Scripted, anything else stops startup |
| F05 verified candidate | Done, see finding 2 | P03-T19…T21; server-side scope re-verification, SHA-256 per file, SDM-CANON-2 digest, immutable table |
| F06 independent review | Done | P03-T22…T23; reviewer ≠ requester, digest-bound, one verdict per reviewer, immutable |
| F07 owner integration decision | Done | P03-T24…T26; owner decision A (independent Accept always required); MFA + recent session; blocked by emergency stop; patch bundle + SHA-256; no push |
| F08 UI | Done, see finding 3 | Executions view, live refresh, review and decision forms, bundle download, global stop in sidebar |

## Findings carried forward (not blocking)
1. **Network egress is a hosting control.** The workspace never contacts a remote, but limiting package-restore traffic to the registries must be enforced by the worker container's egress allowlist when SDM is deployed (home server). Not enforceable in code.
2. **Check results are exit codes only.** The candidate records each command's exit code and timeout flag; parsed test counts (passed/failed per test) are not stored. Candidate for Phase 4.
3. **UI not exercised end to end.** No frontend test framework exists and the UI was not run against a live API in this phase; build and type-check pass. First owner use should be treated as the UI smoke test.
4. **Operational prerequisites for a real run:** a local bare mirror per repository (`Workspace:MirrorRoot/{repositoryId:N}.git`) and an operator-prepared patch per task (`Agent:ScriptRoot/{taskId:N}.patch`); nothing creates these automatically yet. The worker is not deployed.
5. **Solo owner needs a second account** with the Auditor role to give the independent review required by decision A.
6. Workspace tests use `sh`/`sleep`/`git` and therefore run on Linux (CI/container), not on Windows.
7. The plan's state name "Requested" is not used: admission is atomic, so an execution starts as Admitted. Behaviour matches the plan's intent.
8. Earlier residuals stay open: PostgreSQL 18.7 compatibility (D-07, D-18) and `HANDOFF.md` limitations 1–9.
