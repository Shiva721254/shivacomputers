# Threat model — Phase 1

Assets: owner account and session; repository metadata; audit history; future GitHub credentials (none exist in Phase 1).

| Threat | Mitigation | Verified by |
|---|---|---|
| Credential stuffing / brute force | Lockout 5/15 min, rate-limited auth endpoints, 14-char passwords, MFA | T15, T16 |
| Session theft / fixation | `__Host-` Secure HttpOnly SameSite=Strict cookie, regenerated on sign-in, absolute 8 h limit, immediate revocation | T14 |
| CSRF | Antiforgery header on all unsafe API calls | T13 |
| Broken access control (IDOR, cross-project) | Policy + membership checks in application services | T10–T12 |
| Default/embedded credentials | None in code/config; CLI provisioning from environment | T16 |
| SSRF / unsafe provider destination | Fixed origin, path allowlist, Link header validation, no redirects to other hosts | T17 |
| Unintended GitHub writes | Observer port is read-only; adapter GET-only; adapter not registered | T18, T40 |
| Stale or duplicate workers corrupting state | Advisory lock, SKIP LOCKED, one-running index, fencing check in transaction | T29–T31 |
| False "access lost" on partial data | Only complete inventories remove access | T24, T25 |
| Audit tampering | Append-only trigger and privilege revoke; app role cannot alter schema | T37 |
| XSS / clickjacking | Vue escaping, strict CSP, frame-ancestors none | T33, browser CSP check |
| Dependency compromise | Pinned versions, lock files, audits | T01, T02, T08 |

Out of scope (Phase 2+): live GitHub App credentials and webhooks, secret storage, hosting/TLS termination, AI services, untrusted code execution.
