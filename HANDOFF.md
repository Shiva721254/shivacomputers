# Handoff — SDM-P01 rev 1.1 with R01 remediation

## Baseline and remediation
- Original SDM-P01 candidate: commit `33b3619d53dcf0dbe7c2b96b02a579f9d28954e8`, tree `c58662645befc252bf8aa739ffb1cc29fd832b1a` (branch `feature/sdm-p01-foundation`, kept unchanged).
- R01 remediation: branch `remediation/sdm-p01-r01`, one commit on top of the baseline, modifying only the 23 authorized paths. All other 83 files keep their blob IDs and modes. The tracked inventory stays at exactly 106 files, with no migration or lock-file changes.
- The final candidate identity (commit, parent, tree, `git ls-tree -r`) is recorded in the R01 evidence package (`GIT-PROVENANCE.txt`, `manifest.json`), not here, because this file is part of that commit.
- **Independent ChatGPT acceptance: pending** for the R01 candidate. GitHub publication stays blocked until it is recorded.

## R01 corrections (ChatGPT findings F01–F06)
| Finding | Correction |
|---|---|
| F01 MFA enrolment | Setup moved from GET to a CSRF-protected POST. Repeat enrolment and recovery-code regeneration are refused (409). Codes must be exactly 6 digits, never truncated. Every Identity result is checked, and a failed write clears the change tracker, so no MFA-satisfied session is issued. Concurrent enrolment is serialized by the Identity concurrency stamp. A per-user MFA limiter is enforced in the endpoints. |
| F02 Partial observations | Each snapshot records branch, PR and CI completeness separately. Branches are removed only after an authoritative full list; PR and CI rows are never removed. A 304 counts as complete only when cached data exists. Partial children produce a Partial run and mark the repository Stale; access-loss rules are unchanged. |
| F03 Adapter restrictions | Exact endpoint shapes are enforced, with validated repository IDs and query parameters. Pagination must keep the same operation and repository and advance one page at a time. Redirects and 3xx responses are rejected. The 5 MB body cap is enforced while streaming. The adapter is still unregistered. |
| F04 Bounded recovery | The attempt budget is enforced at claim time, so expired-lease recovery cannot exceed 3 attempts. Exhausted jobs become audited `Failed` (`attempts_exhausted`), the lease is released in the same transaction, and other jobs are not blocked. Losing the lease cancels provider work and nothing is written. |
| F05 Test isolation | Compose requires a unique run ID and port. The volume is project-scoped, resources are labelled, and the port is bound to loopback only. A bind-based port pre-check is documented. |
| F06 Provenance | `global.json` now uses `latestPatch` on 10.0.115. The evidence includes full git provenance, protected-blob verification, machine-readable test results and the detached browser procedure. |

## Known limitations and deviations
1. **PostgreSQL:** all database evidence comes from a PostgreSQL 16.15 local cluster. The PostgreSQL 18.7 Compose run is **NOT EXECUTED**: the Docker daemon is not running, and starting it would be an unauthorized host change. 18.7 compatibility is unverified.
2. **SDK:** .NET SDK 10.0.115 / runtime 10.0.15 is used instead of the planned 10.0.404.
3. **Browser:** verification used headless Chromium with an emulated 390px mobile viewport, not a physical device.
4. **CI:** there is no CI; all evidence is local.
5. **Real GitHub adapter:** tested with fixtures only. There is no ETag body cache, so a real 304 without cached data is reported as `not_modified_without_cache`.
6. **Rate limiting:** login and second-factor endpoints are limited per client address; MFA enrolment is limited per user. The shared limiter middleware still runs before authentication (Program.cs was outside R01 scope).
7. **Recovery codes:** they can only be issued at first enrolment. A reset or regeneration flow is future work.

## Continuation checkpoint
Next milestone: **SDM-P02 — Project Governance, Approval Management and Policy Enforcement. Planning only.**

Inputs for SDM-P02:
- this handoff
- the R01 evidence package
- ChatGPT's acceptance outcome for the R01 candidate

Do not implement Phase 2 until an approved SDM-P02 package exists.
