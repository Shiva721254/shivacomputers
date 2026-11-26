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
