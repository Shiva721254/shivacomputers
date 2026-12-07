# Handoff — SDM-P02-R02 canonicalization remediation candidate (on SDM-P02-R01 candidate fb11f1d)

> **Outdated (7 Dec 2026):** this handoff describes the SDM-P02-R02 candidate. Phases 3 and 4 have since been merged into `develop`; see [README.md](README.md) (Status) and [docs/ACCEPTANCE-P04.md](docs/ACCEPTANCE-P04.md). Start with the root [AGENTS.md](../AGENTS.md).

## Candidate lineage
| Stage | Commit | Tree | Branch (local only) |
|---|---|---|---|
| SDM-P01 foundation | `33b3619d53dcf0dbe7c2b96b02a579f9d28954e8` | `c58662645befc252bf8aa739ffb1cc29fd832b1a` | feature/sdm-p01-foundation |
| R01 remediation (F01–F06) | `86b252d3e4a536b9dd1d896da542bc7fb696aabd` | `04bf18c3818b7682fe2c8099842ce031529bbd79` | remediation/sdm-p01-r01 |
| R02 remediation (IR03-F01–F03) | `88e531e36b5a48d925d9a0aa65a216aa7740733c` | `0bd2b1673064358ac9949a25cc507e8dc7596341` | remediation/sdm-p01-r02 |
| SDM-P02 governance | `6cb46f9643959648765fae0e3fd5bef30628606a` | `159e657fee390362c17f5289571908aba461f3b2` | feature/sdm-p02-governance |
| SDM-P02-R01 remediation (F01–F04) | `fb11f1d6707eb71681aa74709388bbf32ec01dfb` | `86c724527d45d88d028b29c251e6b840202092bd` | candidate/sdm-p02-r01 |
| SDM-P02-R02 canonicalization | see `GIT-PROVENANCE-R02.txt` in the R02 evidence | — | candidate/sdm-p02-r02 |

- This file is part of the R02 commit, so its final identity, a verifiable Git bundle and the full `git ls-tree -r` output are recorded only in the detached evidence (`GIT-PROVENANCE-R02.txt`).
- The tracked inventory stays at 136 files. R01 modified only paths among its 19 authorized files; the 117 R01-protected and 84 originally protected files keep their content; no migration, snapshot, dependency, lock, Identity, worker or observer change; no create, delete, rename or mode change.
- R02 (owner-authorized) additionally modified `Directory.Build.props`, `src/Shiva.DevOps.Domain/GovernanceAuthority.cs` and `src/Shiva.DevOps.Domain/GovernancePlanning.cs`; inventory still 136 files, no migration change.
- **Independent ChatGPT acceptance: pending** for the R02 candidate. No publication, push or merge until it is recorded and separately authorized.

## SDM-P02-R02 corrections
| Item | Correction |
|---|---|
| R01-IR-05 NFC | Verified first: with `InvariantGlobalization=true`, `Normalize(FormC)` returned input unchanged and `IsNormalized` wrongly reported true. Now `InvariantGlobalization=false` (ICU); a known-answer probe fails closed if NFC does not compose. |
| Historical digests | Recognised as SDM-CANON-1 *as executed* (verbatim strings). Legacy records verify only under it; bytes and digests are never rewritten; no digest substitution. |
| Version-aware canonicalization | New proposals declare `SDM-CANON-2`; integrity = stored text exactly canonical under its declared rules; unknown/forged rules fail closed even with consistent digests; legacy documents never authorize (`LEGACY_CANONICALIZATION`). |
| Ingress | Real NFC; unassigned code points rejected (cross-version stability). Handoff creation re-verifies its seal before persisting. |
| Export | `digestAlgorithm` SDM-CANON-2 (NFC string values). |
| Culture | Ordinal comparisons throughout (audited); canonical output identical under 8 cultures; full suite run under several `LANG` environments. |

## SDM-P02-R01 corrections
| Finding | Correction |
|---|---|
| F01 Historical regression | The protected-era test now migrates an empty isolated database to exactly `InitialFoundation` via EF `IMigrator` (`TestDatabase.CreateAtMigrationAsync`); its 24-table, one-history-row, zero-account and sixteen-name assertions are unchanged and pass. Fresh and upgrade 46-table checks remain separate. |
| F02 Complete immutable assignment | Proposals capture a `complete-1` snapshot (task text, milestone, requirement revision text/criteria, prerequisites, binding ids and the full declared inventory, effective policies, verification requirements) inside schema 1. Exports read approved content only from it; live state is a separate labelled `current` section. Legacy snapshots stay byte-identical and fail closed (`snapshot_incomplete`) for approval and export. |
| F03 Full canonical digest | `exportDigest` covers the complete returned payload except itself (SDM-CANON-1, kinds `assignment-export`/`handoff-export`), independently recomputed in tests; integrity only, not a signature. |
| F04 Bounds and quotas | Final export body ≤ 1,048,576 bytes or 422 `export_too_large` without success audit. Preview quota serialized per user by a dedicated advisory-lock namespace, clock sampled after the lock, rolling 60 s count of admitted evaluations across sessions and projects; rejections never extend the window; stop/revoke unaffected. |
| Accepted residuals (R01) | ARCH-6: quota window uses the application clock and assumes a single API node or synchronized clocks. SEC-6: failing previews (validation, 404, rollback) are not counted toward the quota by design; they are audited. QA-13: quota identity is the immutable user UUID; there is no rename path. R2-SEC-1: 503 quota_busy is not audited (never admits). R01-IR-05: resolved in R02 (see above). |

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
5. **Unicode normalization (resolved in R02):** ICU globalization is now required at runtime (libicu). Legacy pre-R02 records keep their verbatim (non-composed) text and verify under SDM-CANON-1 as executed; they cannot be approved or exported as assignments. Text containing characters newer than the runtime's Unicode tables is rejected at ingress. **Deployment requirement:** libicu on every host, ideally at least the runtime's Unicode version (.NET 10 = Unicode 16.0; verified host libicu 74 = Unicode 15.1, see GOVERNANCE-CONTRACTS "Unicode version skew").
6. **Recent-session proxy:** approval and resume rely on the session issue time (≤ 10 minutes), not a step-up challenge.
7. **Runtime DB role:** the API can insert authorized rows; append-only guarantees do not protect against a malicious database superuser.
8. **Real GitHub adapter:** unchanged from R02, fixture and loopback tested only, never registered.
9. **Recovery codes:** issued once; no regeneration flow.

## Continuation checkpoint
Next milestone: **independent ChatGPT acceptance of the SDM-P02-R02 candidate** (evidence package `SDM-P02-R02-Evidence.zip`). After acceptance, a separately authorized decision on private publication; then SDM-P03 planning (execution lifecycle). Do not implement Phase 3 without an approved SDM-P03 package.
