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
| D-08 | .NET SDK 10.0.115 instead of 10.0.404 | Version available from the distribution package; same runtime major/minor. global.json pins 10.0.115 |
| D-09 | xunit.v3 on Microsoft.Testing.Platform | Supported runner for .NET 10 `dotnet test --project` |
| D-10 | Browser verification with headless Chromium via Playwright | Real browser engine available locally; mobile is emulated, not a physical device |
| D-11 | API must be served over HTTPS, also locally | Secure cookies and antiforgery enforce SSL; plain HTTP sign-in returns an error by design |
