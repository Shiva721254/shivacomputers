# Handoff — SDM-P02 rev 1.0 governance candidate (on accepted SDM-P01 R02)

## Candidate lineage
| Stage | Commit | Tree | Branch (local only) |
|---|---|---|---|
| SDM-P01 foundation | `33b3619d53dcf0dbe7c2b96b02a579f9d28954e8` | `c58662645befc252bf8aa739ffb1cc29fd832b1a` | feature/sdm-p01-foundation |
| R01 remediation (F01–F06) | `86b252d3e4a536b9dd1d896da542bc7fb696aabd` | `04bf18c3818b7682fe2c8099842ce031529bbd79` | remediation/sdm-p01-r01 |
| R02 remediation (IR03-F01–F03) | `88e531e36b5a48d925d9a0aa65a216aa7740733c` | `0bd2b1673064358ac9949a25cc507e8dc7596341` | remediation/sdm-p01-r02 |
| SDM-P02 governance | see `GIT-PROVENANCE.txt` in the P02 evidence | — | feature/sdm-p02-governance |

- This file is part of the P02 commit, so the final P02 identity, a verifiable Git bundle and the full `git ls-tree -r` output are recorded only in the detached evidence.
- The tracked inventory is 136 files: 85 protected baseline files unchanged, 21 modified, 28 named new files and 2 generated migration files. No dependency, lock-file, workflow, deletion, rename or mode change; the initial migration is unchanged.
- **Independent ChatGPT acceptance: pending** for the P02 candidate. No publication, push or merge until it is recorded and separately authorized.

## SDM-P02 delivered
Local governance (P02-F01–F24): milestones, requirements and immutable revisions, tasks and dependencies, declared repository baselines, canonical programme proposals, human approval, immutable grants with projections, revocation and material-drift invalidation, policy previews (never execution), policy revisions and assignments, project/global emergency stop with epochs, architecture decisions, risks, handoff checkpoints and planning exports. 22 additive tables through `GovernanceFoundation`. Vue views Milestones, Tasks, Approvals, Governance, Knowledge. The deferred `docs/OPERATIONS.md` code correction (R02 limitation 7) is done.

## R02 corrections
| Finding | Correction |
|---|---|
| IR03-F01 Atomic MFA enrolment | `IdentityEndpoints.EnrolAtomicallyAsync` handles enrolment in one PostgreSQL transaction on the request's `SdmDbContext`, the same scoped instance Identity's EF store saves through. In order: clear tracked state, lock the user row `FOR UPDATE`, recheck eligibility and the code, enable MFA, store 10 recovery codes, rotate the security stamp, commit. Any failure, exception or cancellation rolls back and clears tracked changes, then returns 409. The MFA session (original issue time kept) and the codes are issued only after commit. CSRF, the per-user rate limit, the repeat-enrolment refusal and strict codes are unchanged. |
| IR03-F02 HTTP 304 | Phase 1 has no validator cache, so an unsolicited 304 is never authoritative: last-known rows are kept, nothing is removed or fabricated, the repository is marked Stale, and the run is Partial (`child_not_modified_unverified`; `inventory_not_modified_unverified` for the inventory). The repository-level "previously observed" inference was removed. |
| IR03-F03 Redirect prevention | `GitHubObserver` no longer accepts an external `HttpClient`. `CreateProduction` builds the transport itself: `SocketsHttpHandler`, `AllowAutoRedirect = false`, no cookies, no decompression. `ForControlledTransport` (verification only) refuses redirect-capable handlers, delegating chains and unknown handler types. Final-URI validation is kept as defense in depth. The adapter is still unregistered at startup. |

## Known limitations and deviations
1. **PostgreSQL 18.7 runtime compatibility is unverified.** All database evidence comes from a PostgreSQL 16.15 isolated cluster; the 18.7 Compose run was **not executed** (no Docker daemon; starting one would be an unauthorized host change).
2. **Toolchain:** .NET SDK 10.0.115 / runtime 10.0.15 (planned 10.0.404).
3. **Browser:** headless Chromium with emulated mobile viewports; no physical device, no assistive-technology run.
4. **Declared inventories:** repository baselines and candidates are owner declarations checked against synthetic observations, not verified source. Unobserved remote changes, or a change that reverts between observations, cannot be detected.
5. **Historical table-count test:** `PersistenceTests.InitialMigrationCreatesTheSixteenApplicationTablesAndIdentityTables` (protected, P01-T19) asserts the historical 24-table layout and fails on the 46-table candidate by design. It passes in the historical lane; the candidate lane verifies both layouts in `GovernancePersistenceTests`.
6. **Recent-session proxy:** approval and resume rely on the session issue time (≤ 10 minutes), not a step-up challenge.
7. **Runtime DB role:** the API can insert authorized rows; append-only guarantees do not protect against a malicious database superuser.
8. **Real GitHub adapter:** unchanged from R02, fixture and loopback tested only, never registered.
9. **Recovery codes:** issued once; no regeneration flow.

## Continuation checkpoint
Next milestone: **independent ChatGPT acceptance of the SDM-P02 candidate** (evidence package `SDM-P02-Evidence.zip`). After acceptance, a separately authorized decision on private publication; then SDM-P03 planning (execution lifecycle). Do not implement Phase 3 without an approved SDM-P03 package.
