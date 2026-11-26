# Handoff — SDM-P01 rev 1.1 with R01 and R02 remediation

## Candidate lineage
| Stage | Commit | Tree | Branch (local only) |
|---|---|---|---|
| SDM-P01 foundation | `33b3619d53dcf0dbe7c2b96b02a579f9d28954e8` | `c58662645befc252bf8aa739ffb1cc29fd832b1a` | feature/sdm-p01-foundation |
| R01 remediation (F01–F06) | `86b252d3e4a536b9dd1d896da542bc7fb696aabd` | `04bf18c3818b7682fe2c8099842ce031529bbd79` | remediation/sdm-p01-r01 |
| R02 remediation (IR03-F01–F03) | see `GIT-PROVENANCE.txt` in the R02 evidence | — | remediation/sdm-p01-r02 |

- This file is part of the R02 commit, so the final R02 identity, a verifiable Git bundle and the full `git ls-tree -r` output are recorded only in the detached evidence.
- The tracked inventory stays at 106 files.
- R02 modified only authorized paths among its 12. The 94 R02-protected files and the 83 originally protected files keep their blobs and modes.
- There are no migration, dependency or lock-file changes.
- **Independent ChatGPT acceptance: pending** for the R02 candidate. Publication to `ShivaComputers-nl/shiva-devops-manager` (private) stays blocked until it is recorded.

## R02 corrections
| Finding | Correction |
|---|---|
| IR03-F01 Atomic MFA enrolment | `IdentityEndpoints.EnrolAtomicallyAsync` handles enrolment in one PostgreSQL transaction on the request's `SdmDbContext`, the same scoped instance Identity's EF store saves through. In order: clear tracked state, lock the user row `FOR UPDATE`, recheck eligibility and the code, enable MFA, store 10 recovery codes, rotate the security stamp, commit. Any failure, exception or cancellation rolls back and clears tracked changes, then returns 409. The MFA session (original issue time kept) and the codes are issued only after commit. CSRF, the per-user rate limit, the repeat-enrolment refusal and strict codes are unchanged. |
| IR03-F02 HTTP 304 | Phase 1 has no validator cache, so an unsolicited 304 is never authoritative: last-known rows are kept, nothing is removed or fabricated, the repository is marked Stale, and the run is Partial (`child_not_modified_unverified`; `inventory_not_modified_unverified` for the inventory). The repository-level "previously observed" inference was removed. |
| IR03-F03 Redirect prevention | `GitHubObserver` no longer accepts an external `HttpClient`. `CreateProduction` builds the transport itself: `SocketsHttpHandler`, `AllowAutoRedirect = false`, no cookies, no decompression. `ForControlledTransport` (verification only) refuses redirect-capable handlers, delegating chains and unknown handler types. Final-URI validation is kept as defense in depth. The adapter is still unregistered at startup. |

## Known limitations and deviations
1. **PostgreSQL 18.7 runtime compatibility is unverified.** All database evidence comes from a PostgreSQL 16.15 isolated cluster. The 18.7 Compose provisioning, test run and cleanup were **not executed**: there is no Docker daemon, and starting one would be an unauthorized host change. The static Compose ownership assessment from R01 still applies. No Docker execution is claimed.
2. **Toolchain:** .NET SDK 10.0.115 / runtime 10.0.15 (planned 10.0.404). `global.json` pins `latestPatch`.
3. **Browser:** headless Chromium with an emulated 390px mobile viewport. No physical device, no CI.
4. **Real GitHub adapter:** fixture and loopback tested only; no live GitHub. The production handler honours an environment-configured proxy; the redirect tests bypass it only to reach the loopback server.
5. **Rate limiting:** login and second-factor endpoints are limited per client address, MFA enrolment per user. The shared limiter middleware still runs before authentication (Program.cs is outside scope).
6. **Recovery codes:** issued once only; there is no regeneration flow in Phase 1.
7. **Documentation discrepancy outside R02 scope:** `docs/OPERATIONS.md` (protected in R02) still lists the retired code `not_modified_without_cache`. The current codes are `child_not_modified_unverified` and `inventory_not_modified_unverified`. The required correction is a one-line edit to that file; it needs a scope extension. Proposed for the next authorized change.
8. **Cancellation tests:** cancellation before commit is verified by raising `OperationCanceledException` at the persistence stage inside the request, not by aborting the client connection mid-request.

## Continuation checkpoint
Next milestone: **SDM-P02 — Project Governance, Approval Management and Policy Enforcement. Planning only.**

Inputs for SDM-P02:
- this handoff
- the R02 evidence package
- ChatGPT's acceptance outcome for the R02 candidate

Do not implement Phase 2 until an approved SDM-P02 package exists.
