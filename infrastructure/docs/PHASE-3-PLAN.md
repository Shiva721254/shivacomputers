# Phase 3 plan — SDM-P03 Execution Lifecycle (proposal for owner approval)

Status: **approved by the owner on 1 Dec 2026.** Progress: T00 done, F01 done (P03-T01…T06), F02 done (P03-T07…T10), F03 done (P03-T11…T15), F04 done (P03-T16…T18), F05 done (P03-T19…T21), F06 done (P03-T22…T23), F07 done (P03-T24…T26; owner decision A: integration always requires an independent Accept), F08 done. **Accepted with findings on 2 Dec 2026** (docs/ACCEPTANCE-P03.md; 351/351 tests, two clean runs); awaiting owner approval to merge.

## Goal
Let an approved grant turn into real, *contained* work: a task is executed by an agent in an isolated workspace,
the result becomes a verified candidate (diff + test evidence), an independent review is recorded, and the owner
decides whether to integrate. Phase 3 still never writes to GitHub or production: integration produces a signed
patch bundle that the owner applies.

## In scope
| Ref | Capability | Notes |
|---|---|---|
| T00 | Fix flaky restore test (from P02-R02 acceptance) | Test isolation only |
| F01 | Execution requests | Created only from an Active grant; full policy evaluation (no longer preview-only for the single operation `CandidatePrepare`); state machine Requested → Admitted → Running → CandidateReady / Failed / Cancelled |
| F02 | Runner worker | Reuses the Phase 1 job/outbox/lease/fencing design; one execution per task; emergency stop and revocation cancel running work within one heartbeat |
| F03 | Isolated workspace | Fresh clone of the *declared* baseline into a throw-away directory; allowlisted commands only (restore, build, test, format); no network except package registries; hard time/CPU/disk limits |
| F04 | Agent port | `IExecutionAgent` with a deterministic **scripted agent** only (applies a prepared patch). Real AI agents are Phase 4 |
| F05 | Verified candidate | Diff limited to the grant's declared paths (otherwise rejected), SHA-256 of every artifact, test results parsed and stored, canonical candidate digest (SDM-CANON-2) |
| F06 | Independent review record | Reviewer identity ≠ executor; verdict Accept / Changes requested bound to the candidate digest |
| F07 | Owner integration decision | MFA + recent session; output is a patch bundle + checksum download; no push |
| F08 | UI | Executions, Candidates, Reviews views; live status; stop button always visible |

## Out of scope (Phase 4+)
Real AI agents and paid API usage; GitHub writes (branch push, PR, merge); CI binding; deployment; home-server hosting.

## Safety rules carried over
Emergency stop beats everything; material drift invalidates; append-only audit for every transition; text from repositories and tasks is data, never instructions; no secrets in workspaces.

## Acceptance
Each F-item gets scenarios P03-T01…; gate = all scenarios pass, Claude acceptance record, owner approval to merge.

## Estimate
About 4–6 working sessions: F01–F02 (2), F03–F05 (2), F06–F08 + acceptance (1–2).

## Decisions needed from the owner
1. Approve this scope (or remove items).
2. Confirm "no GitHub writes in Phase 3" (patch bundle instead).
