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

## Phase 2 governance threats
| Threat | Control | Scenarios |
|---|---|---|
| Stolen owner session approves | MFA + recent session for approve/resume; exact digest; acknowledgement; audit | P02-T12, T13 |
| Grant tampering | Immutable rows (triggers + revokes), digests, projection re-verification on every preview | P02-T31, T40 |
| Changed task/requirement/baseline after approval | Snapshot standing checks; observed material drift invalidates irreversibly | P02-T14, T21 |
| Self-approval / service impersonation | Claims only from session; body identity fields rejected; sync service cannot mutate | P02-T15 |
| Prompt injection via repository or task text | Text is data; deterministic policy; no execution path | P02-T29 |
| Cross-project references | Composite FKs, resource-scoped lookups, 404 parity | P02-T32, T45 |
| Protected branch/path change | Hard-protected refs and paths, policy intersection | P02-T19, T20, T39 |
| Replay / duplicate approval | Per-actor idempotency, unique decision per proposal, serializable approval | P02-T33, T34, T37 |
| Lost commit outcome | 503 without blind retry; reconciliation by key | P02-T38 |
| Restore resurrects authority | Post-restore stop and epoch increment | P02-T52 |
| Resource exhaustion | Body/graph/scope/task limits, mutation and preview quotas | P02-T43 |
| XSS / export injection | No `v-html`; JSON escaping; fenced Markdown with fence-breaking | P02-T49 |
