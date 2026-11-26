# Security

## Reporting
This is a private project. Report issues to the owner directly; do not open public issues containing details.

## Controls implemented in Phase 1
- **Authentication:** ASP.NET Core Identity, no registration, CLI provisioning only, no default credentials. Passwords ≥ 14 characters; lockout after 5 failures for 15 minutes; auth endpoints rate-limited.
- **Session:** cookie `__Host-sdm.session` — Secure, HttpOnly, SameSite=Strict, 30-minute sliding and 8-hour absolute lifetime; security-stamp validated on every request so revocation is immediate.
- **MFA:** TOTP with 10 single-use recovery codes; Owner operations require Owner role **and** an MFA-authenticated session; owners are forced to enrol before using the app.
- **CSRF:** antiforgery token required in `X-XSRF-TOKEN` on every unsafe `/api` request (403 `csrf_invalid`).
- **Authorization:** policy-based; project access requires membership; Observer/Auditor roles cannot perform owner operations.
- **Headers:** strict CSP (`default-src 'self'`), `frame-ancestors 'none'`, nosniff, no-referrer, `Cache-Control: no-store` on API responses.
- **Database:** separate roles — `sdm_migrator` (schema owner), `sdm_app` (DML only), `sdm_backup` (read-only). Audit table is append-only (trigger + privilege revoke).
- **Provider boundary:** observer interface exposes reads only; real adapter fixed to `https://api.github.com`, path allowlist, GET only, validated pagination links, not registered in Phase 1. Startup fails closed unless `Observer:Mode=Synthetic`.
- **Supply chain:** pinned versions, lock files, locked restore/`npm ci`, NuGet audit, `npm audit`.

## Out of scope in Phase 1
Live GitHub credentials, webhooks, any write integration, AI services, hosting hardening, untrusted-worker isolation. See docs/THREAT-MODEL.md.
