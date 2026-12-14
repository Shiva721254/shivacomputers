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
| D-19 | (P02) Canonical documents stored as `text`, not `jsonb` | The exact canonical bytes must be stored verbatim for digest verification; `jsonb` reorders and normalizes |
| D-20 | (P02) Program.cs, IdentityEndpoints and Contracts stay protected; governance controllers read the bounded raw body and services enforce access | Strict JSON, 413/415/422 and the mutation envelope without touching protected composition and identity code |
| D-21 | (P02) Recent session = `sdm:issued` claim ≤ 10 minutes old (30 s future tolerance) | Re-authentication proxy for approve and resume without a new login path; stop is never delayed |
| D-22 | (P02) Proposals and grants serialize on transaction-scoped advisory locks | The runtime role has no UPDATE on append-only rows, which `SELECT … FOR UPDATE` requires |
| D-23 | (P02) Previews run READ COMMITTED | Previews must never abort or delay an emergency stop or revocation under SSI; each statement sees committed state |
| D-24 | (P02) Repository inventories are owner declarations (`inventoryAssurance: Declared`) | Phase 2 has no verified source reader; limitations are shown in UI, API and exports |
| D-25 | (P02) Execution tasks can reach Ready without a binding; the proposal requires one | Keeps task lifecycle simple; authority is checked where it is created |
| D-26 | (P02) Strict JSON keeps unknown/duplicate rejection but allows omitted optional members | `RespectRequiredConstructorParameters` would reject optional PATCH members; required values are validated by the domain |
| D-27 | (P02) Tests re-authenticate after moving the test clock with a recovery code | Identity's authenticator check uses wall-clock time; the recovery-code path is the existing second-factor route |
| D-28 | (P02) Post-restore procedure re-applies ACLs and stops governance with a new epoch | `pg_restore --no-privileges` drops revokes; restored grants must never become usable |
| D-29 | (P04 follow-up) Owner retry/cancel of deliveries: retry only from Failed (fresh attempt budget, resumes at the PR step when already pushed, blocked by emergency stop); cancel from Pending/Pushed/Failed (reason required, never blocked by a stop); both refused while a worker lease is active | Closes ACCEPTANCE-P04 finding 4 without a second write path; the lease check plus the worker's cancelled-state guard prevent a cancelled delivery from being overwritten |
| D-30 | (P05-F01, owner approval 14 Dec 2026) Read-only real GitHub: `Observer:Mode` = `Synthetic` (default) or `GitHub`; GitHub mode uses a **separate read-only GitHub App** (actions, contents, metadata, pull_requests: read), one configured installation and an explicit repository allowlist; supersedes D-06 | Real data first without any write path: the token is down-scoped and discarded when broader than read, other installations (including the synthetic one) are refused locally, and writes stay a separate App behind `GitHub:WriteMode` |
