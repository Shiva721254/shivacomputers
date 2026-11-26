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
