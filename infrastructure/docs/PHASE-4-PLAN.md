# SDM Phase 4 plan — GitHub delivery, operations readiness

Status: **approved by the owner on 2 Dec 2026.** Progress: T00 done (P04-T01…T02), F01 done (P04-T03…T05), F02 done (P04-T06…T08), F03 done (P04-T09…T11), F04 + F05 done (P04-T12…T15; 366/366 tests pass; deliveries push to the grant's approved target ref instead of sdm/…, see ARCHITECTURE.md), F06 done (deploy/ + HOME-SERVER-RUNBOOK.md; Compose validated, images not built here), F07 done (7 frontend tests), F08 done (grant-membership; 367/367 backend tests pass). **Accepted with findings on 2 Dec 2026** (docs/ACCEPTANCE-P04.md); awaiting owner approval to merge.

## Owner decisions (2 Dec 2026)
| Topic | Decision |
|---|---|
| Agent | **No AI yet.** The deterministic scripted agent stays; Phase 4 does not add paid or AI services. |
| GitHub | **Push a branch and open a PR** after an Integrate decision. Merging always stays with the owner. Never `main`/protected refs, never force-push. |
| Hosting | **Home server later.** Phase 4 delivers a deployment package and runbook; nothing is deployed. STRATO webspace cannot run SDM. |

## Goal
Turn an integrated candidate into a reviewable GitHub pull request without manual patch handling, remove the manual setup found in the Phase 3 acceptance, and make SDM ready to install on the home server.

## In scope
| Ref | Capability | Notes |
|---|---|---|
| T00 | Parsed test results (P03 finding 2) | The Test command writes TRX; the candidate stores passed/failed/skipped counts and failing test names (bounded), inside the canonical document |
| F01 | GitHub App write credentials | Separate write-capable GitHub App installation limited to selected repositories, permissions `contents:write` + `pull_requests:write` only; private key outside the database; config `GitHub:WriteMode` = `Off` (default) \| `Enabled`; anything else stops startup |
| F02 | Mirror sync (P03 finding 4) | Worker keeps the local bare mirrors (`{repositoryId}.git`) up to date with fetch-only access; workspaces keep using only the mirror |
| F03 | Prepared patch upload (P03 finding 4) | Owner uploads the prepared patch per task through the API/UI (≤ 1 MB, SHA-256 recorded, audited) instead of a file drop |
| F04 | Delivery job | After Integrate, an outbox job creates branch `sdm/{taskCode}-{digest12}` from the baseline commit with exactly the candidate tree, verifies the pushed tree equals the candidate tree, then opens a PR into the grant's target ref. Idempotent; refuses if the branch exists with other content; blocked by emergency stop, revocation or `WriteMode=Off`; every step audited |
| F05 | Delivery status in the UI | Executions page shows branch, PR link and delivery state; retry only through the same idempotent job |
| F06 | Deployment package (P03 finding 1) | Docker Compose for API, worker, PostgreSQL and an egress proxy that only allows the package registries and GitHub; backups; runbook for the home server. Not deployed |
| F07 | Frontend tests (P03 finding 3) | Vitest + Vue Test Utils for the Executions view (decision form rules, stop button, live refresh) and the API client |
| F08 | Reviewer account (P03 finding 5) | Documented owner flow to create a second account with the Auditor role, plus an Account page hint |

## Out of scope (Phase 5+)
AI agents and paid API usage; merging PRs, pushing to `main`/`master`/release refs, force-push, tag changes; CI result binding; live deployment.

## Safety rules carried over
Emergency stop beats everything; nothing leaves SDM without an owner Integrate decision bound to the candidate digest and an independent Accept (decision A); the pushed tree must equal the verified candidate; append-only audit; repository text is data, never instructions; no secrets in workspaces or the database.

## Acceptance
Each item gets scenarios P04-T01…; GitHub writes are tested against a local fake GitHub server (no live writes in tests). Gate = all scenarios pass, Claude acceptance record, owner approval to merge.

## Estimate
About 4–5 working sessions: T00–F03 (2), F04–F05 (1–2), F06–F08 + acceptance (1).
