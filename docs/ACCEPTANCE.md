# Acceptance — SDM-P01

All 40 scenarios (P01-T01 … P01-T40) are defined in the SDM-P01 acceptance specification and dispositioned PASS / FAIL / BLOCKED / NOT EXECUTED in the evidence package (`ACCEPTANCE-SCENARIOS.json`), with method, command, exit status and artifact reference.

How each group is verified:
- T01–T08: locked restore, `npm ci`, Release build, `vue-tsc`, Vite build, ArchitectureTests, tracked-path comparison, NuGet/npm audits.
- T09–T18, T37: integration tests against the real API (WebApplicationFactory over HTTPS) and isolated PostgreSQL; tests carry `Trait("Scenario","P01-Txx")`.
- T19–T32, T38: persistence, observer-fixture, synchronization and recovery tests on real PostgreSQL (no in-memory substitutes), including `pg_dump`/`pg_restore` into a separate database.
- T33–T36: real-browser run (Chromium, desktop 1440×900 and emulated mobile 390×844).
- T39: this documentation set and HANDOFF.md.
- T40: code inspection + DI fail-closed tests + absence of workflows and credentials.

Gate: publication requires every mandatory scenario PASS **and** independent ChatGPT acceptance of the frozen candidate. Implementation self-review does not satisfy that gate.

## SDM-P01-R01 supplemental scenarios
ChatGPT's independent review of candidate `33b3619` raised findings F01–F06. R01 adds 20 mandatory scenarios (R01-T01 … R01-T20), so **60 scenarios** in total are dispositioned in the R01 evidence package.

| IDs | Finding | Verified by |
|---|---|---|
| R01-T01–T07 | F01 MFA enrolment | AuthorizationTests (real API over HTTPS, real PostgreSQL) |
| R01-T08–T10 | F02 partial observations | RepositorySyncTests with a test-only scripted observer; ObserverContractTests (304) |
| R01-T11–T14 | F03 adapter restrictions | ObserverContractTests (controlled HTTP fixtures only) |
| R01-T15–T17 | F04 bounded recovery | RecoveryTests on real PostgreSQL; DomainTests |
| R01-T18 | F05 test-resource isolation | Static `docker compose config` checks + loopback bind pre-check; the 18.7 Compose *run* is recorded separately as NOT EXECUTED (no Docker daemon) |
| R01-T19–T20 | F06 provenance | git ls-tree comparison of the 83 protected blobs/modes; evidence and browser run bound to the final commit |

The original P01-T17 allowlist test was tightened to the exact endpoint shapes required by F03.

## SDM-P01-R02 residual remediation
ChatGPT's independent review of R01 candidate `86b252d` (tree `04bf18c3…`) raised three residual findings. R02 is limited to 12 authorized paths and adds 10 scenarios, so **70 scenarios** are dispositioned in the R02 evidence package.

| Finding | Correction | Scenarios |
|---|---|---|
| IR03-F01 Atomic MFA enrolment | Enable, recovery codes and security stamp now commit in one PostgreSQL transaction on the request's scoped context, which Identity's EF store shares. The user row is locked `FOR UPDATE` and eligibility rechecked inside it. Any failed result, exception or cancellation rolls back and clears tracked changes. The session and codes are issued only after commit. | R01-T06, R01-T07 (strengthened); R02-T01–T05 |
| IR03-F02 Collection-specific cache correctness | An unsolicited HTTP 304 is never authoritative. It preserves last-known rows, marks the repository Stale and makes the run Partial (`child_not_modified_unverified`). Repository-level history is no longer used as evidence of collection completeness. | R01-T09 (strengthened); R02-T06, R02-T07 |
| IR03-F03 Actual redirect prevention | The adapter owns its transport. `CreateProduction` uses a `SocketsHttpHandler` with `AllowAutoRedirect = false`. `ForControlledTransport` refuses redirect-capable handlers and delegating chains. Verified over a real TLS loopback transport: zero requests reach the redirect target. | R01-T13 (strengthened); R02-T08, R02-T09 |
| Scope and provenance | 94 R02-protected and 83 originally protected files unchanged; verifiable Git bundle | R02-T10 |

Tests that treated repository-level history as cache evidence, or post-redirect detection as prevention, were replaced. The post-redirect check is kept only as a defense-in-depth test.

## SDM-P02 acceptance
60 new scenarios (P02-T01–T60) in addition to the 70 inherited scenarios; automated tests carry `[Trait("Scenario", "P02-Txx")]`. Dispositions, lanes (H1 historical, C1 candidate, M1 migration, R1 recovery, U1 browser) and evidence are recorded in the detached SDM-P02 evidence package, not in this repository. Since SDM-P02-R01 the inherited `PersistenceTests.InitialMigrationCreatesTheSixteenApplicationTablesAndIdentityTables` (P01-T19) migrates an isolated empty database to exactly `20261126094439_InitialFoundation` through EF's migrator, so its original assertions (24 tables, one history row, no built-in accounts, all sixteen names) pass unchanged on the candidate; `GovernancePersistenceTests` verifies the fresh 46-table install and the upgrade separately. Independent ChatGPT acceptance is pending.

## SDM-P02-R01 acceptance
20 supplemental scenarios (P02-R01-T01–T20; 150 in total with the 130 above) covering F01 historical migration target, F02 complete immutable assignment snapshots and legacy handling, F03 full-payload export digests, and F04 export byte bounds and the per-user preview quota. Tests carry `[Trait("Scenario", "P02-R01-Txx")]`. Internal review passes (architecture/database, identity/security, QA/evidence, UX/export) are internal assurance only; independent ChatGPT acceptance remains pending.

## SDM-P02-R02 canonicalization remediation
12 targeted scenarios (P02-R02-T01–T12) in addition to the 150 above: runtime globalization (T01), probe and fail-closed rules (T02), identical SDM-CANON-2 digests for equivalent Unicode forms (T03), determinism and culture independence (T04), historical digest compatibility (T05), legacy/forged canonicalization fails closed (T06), legacy records verifiable but never authorizing; forged rules invalidate grants (T07), ingress NFC and unassigned rejection (T08), pre-R02 checkpoint verification and tamper detection (T09), SDM-CANON-2 export digests (T10), full regression under several `LANG` locales (T11 — evidence lane only, no `[Trait]`; logs `L-*.log` and results `L-*.xunit.xml` in the R02 evidence), and fail-closed behaviour with invariant globalization forced (T12; meaningful in the G-INV lane, where the test prints `FAIL-CLOSED-INVARIANT` and T01/T02 are expected to fail because they detect the misconfiguration). P02-R01-T11 now passes. Internal review only; independent ChatGPT acceptance pending.
