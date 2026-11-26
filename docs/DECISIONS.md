# Decisions

| ID | Decision | Reason |
|---|---|---|
| D-01 | Modular monolith: Api + Worker share Domain/Application/Infrastructure | Single owner, low operational load, clear boundaries |
| D-02 | PostgreSQL with EF Core migrations; separate migrator/app/backup roles | Runtime role cannot alter schema or audit history |
| D-03 | Cookie session (`__Host-`) + antiforgery header instead of bearer tokens | Browser-only client; no token storage in JS |
| D-04 | Durable job table + transactional outbox, leases with fencing tokens | Survives restarts; stale workers cannot overwrite |
| D-05 | Repository identity = provider external ID | Renames do not break history or associations |
| D-06 | Synthetic observer is the only registered provider in Phase 1; startup fails closed otherwise | No live GitHub contact before credentials and acceptance |
| D-07 | Verified on local PostgreSQL 16.15 cluster instead of 18.7 container | Docker and Docker Hub unavailable in the build environment; compose file kept for later use. Deviation to be re-verified on 18.7 |
| D-08 | .NET SDK 10.0.115 (runtime 10.0.15) instead of 10.0.404 | Version available from the distribution package. R01: `global.json` pins 10.0.115 with `rollForward: latestPatch` (10.0.1xx band, never a newer feature band), so the selected toolchain is reproducible; previously `latestFeature` could silently select another band |
| D-09 | xunit.v3 on Microsoft.Testing.Platform | Supported runner for .NET 10 `dotnet test --project` |
| D-10 | Browser verification with headless Chromium via Playwright | Real browser engine available locally; mobile is emulated, not a physical device |
| D-11 | API must be served over HTTPS, also locally | Secure cookies and antiforgery enforce SSL; plain HTTP sign-in returns an error by design |
| D-12 | (R01) MFA setup is a CSRF-protected POST; initial enrolment only; per-user MFA limiter inside the endpoints | GET must not change state. The shared rate-limiting middleware runs before authentication, so a per-user limit is enforced in the handlers (`Security:MfaAttemptsPerMinute`, default 5) |
| D-13 | (R01) Failed Identity writes clear the request change tracker | Prevents a later unrelated SaveChanges (audit) from persisting half-applied authentication state |
| D-14 | (R01) Per-collection completeness (`CollectionState`) on every repository snapshot | Branches are removed only after an authoritative full list; PR/CI rows are never removed; 304 counts as complete only when cached observations exist; partial children make the run Partial |
| D-15 | (R01) Adapter accepts only exact endpoint shapes; pagination bound to operation, repository and next page; no redirects; streamed 5 MB body cap | Closes prefix-allowlist breadth, redirect bypass and unbounded bodies without Content-Length |
| D-16 | (R01) Attempt budget enforced at claim time for retries and expired leases; exhausted jobs become audited `Failed` (`attempts_exhausted`) | Crash loops cannot exceed `MaxAttempts`; exhausted jobs cannot block their installation |
| D-17 | (R01) Compose test database requires a unique run ID and port; project-scoped volume; labels | Several executions can coexist; cleanup removes only the caller's own project |
| D-18 | (R01) PostgreSQL 18.7 Compose run not executed | Docker daemon not running in the build environment; starting it would be an unauthorized host change. 16.15 verification is kept as separate evidence |
