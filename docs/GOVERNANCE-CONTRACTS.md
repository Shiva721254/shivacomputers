# Governance contracts (SDM-P02)

All routes are under `/api/v1/projects/{projectId}` (written `P/`) unless noted. Every response is JSON with `Cache-Control: no-store`; failures are RFC 9457 problem details with a stable `code`.

## Request envelope
| Rule | Behaviour |
|---|---|
| Body | `application/json` only (415), ≤ 1 MiB (413), depth ≤ 16, camelCase exact names, unknown or duplicate members and mistyped values rejected (422). |
| `Idempotency-Key` | Required on every mutation (428). UUID or 16–64 `[A-Za-z0-9-]`. Same actor + route + key + identical body replays the original result; a different body returns 409 `idempotency_conflict`. Keys are per actor. |
| `If-Match` | Required on versioned updates (`"<version>"`): missing 428, malformed 422, stale 412. |
| Quotas | 100 governance mutations per actor per hour (stop and revoke exempt), 30 previews per actor per minute (429 + `Retry-After`). |
| Identity | Actor, role and MFA state come only from the authenticated session; the body cannot carry them. Sync service identities cannot mutate. |

## Access
| Role | Access |
|---|---|
| Owner with MFA | All reads and writes; approve and resume additionally need a session issued ≤ 10 minutes ago (`reauthentication_required`). Stop never needs a recent session. |
| Owner without MFA | 403 `mfa_required`. |
| Auditor (project member) | Planning reads plus proposal, grant, policy, control and handoff details; no assignment export, no preview, no writes. |
| Observer (project member) | Planning reads; repository bindings hidden; progress redacted. |
| Others / foreign or missing project | 404. |

## Routes
Planning: `GET/POST P/milestones`, `GET/PATCH P/milestones/{id}`, `GET/POST P/milestones/{id}/requirements`, `GET/POST P/requirements/{id}/revisions`, `GET P/requirements/{id}/revisions/{revisionId}`, `GET/POST P/tasks`, `GET/PATCH P/tasks/{id}`, `POST P/tasks/{id}/dependencies`, `POST P/tasks/{id}/dependencies/remove`, `POST P/tasks/{id}/requirements`, `POST P/tasks/{id}/repository-bindings`, `GET P/progress`.

Authority: `GET/POST P/proposals`, `GET P/proposals/{id}`, `POST P/proposals/{id}/approve|reject|withdraw`, `GET P/grants`, `GET P/grants/{id}`, `POST P/grants/{id}/revoke`, `POST P/grants/{id}/evaluate`, `GET P/grants/{id}/assignment`, `GET/POST P/policies`, `GET/POST P/policy-assignments`, `GET P/governance-control`, `POST P/governance-control/stop|resume`, `GET /governance-control`, `POST /governance-control/stop|resume`.

Knowledge: `GET/POST P/decisions`, `GET P/decisions/{id}`, `GET/POST P/risks`, `GET/PATCH P/risks/{id}`, `GET/POST P/handoffs`, `GET P/handoffs/{id}`, `GET P/handoffs/{id}/export`.

## Canonicalization (SDM-CANON-1)
Canonical JSON: object keys sorted ordinally, no insignificant whitespace, strings NFC-validated and emitted with relaxed escaping, integers only, timestamps UTC `yyyy-MM-ddTHH:mm:ss.fffffffZ` truncated to microseconds. `digest(kind) = sha256("SDM:<kind>:v1\n" + canonical UTF-8 bytes)`, lowercase hex. Kinds: `proposal`, `grant`, `requirement`, `inventory`, `policy`, `handoff`, `handoff-export`, `assignment-export`. Test vectors: evidence `CANONICALIZATION-VECTORS.json`.

## Proposal document (schema 1)
Captured server-side at submission under the transaction: project (id, code, status, version), tasks (id, code, version, type, state, milestone and its state, requirement revisions with content digests, prerequisites), dependency-graph digest, bindings (exact repository, installation, account, external id, provider mode, ref, commit, tree, observation and association times, default branch, inventory digest), exact scope rules (expected blob/mode from the declared baseline), operation plans (operation, binding, target ref, gate codes), gates, policy assignments and digests, control epochs, prohibitions, `executionAllowed:false`, `inventoryAssurance:"Declared"`.

## Evaluation
Order of reason codes: `EMERGENCY_STOP, GRANT_REVOKED, GRANT_EXPIRED, GRANT_DIGEST_MISMATCH, PROJECT_INACTIVE, TASK_OR_REQUIREMENT_DRIFT, POLICY_DRIFT, CONTROL_EPOCH_DRIFT, REPOSITORY_ACCESS_LOST, BASELINE_UNVERIFIED, BASELINE_DRIFT, OPERATION_NOT_GRANTED, PROTECTED_BRANCH, SCOPE_VIOLATION, GATE_UNVERIFIED`. Decision: `PreviewAllowed` only with no reasons; any non-blocking reason → `Denied`; only `BASELINE_UNVERIFIED`/`GATE_UNVERIFIED` → `Blocked`. Previews run READ COMMITTED, are never cached or replayed, are audited, and return 200 even when denied. Observed material drift (different commit/tree, lost association, account or default-branch change) records one irreversible `MaterialDrift` revocation.

## Exports
Assignment export (Owner only) and handoff export carry `PLANNING EXPORT — NOT AN EXECUTION AUTHORIZATION`; a non-active grant adds `STALE/HISTORICAL — DO NOT EXECUTE`. Both include an export digest and `executionAllowed:false`; user text is data only.
