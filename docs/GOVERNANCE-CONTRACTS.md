# Governance contracts (SDM-P02)

All routes are under `/api/v1/projects/{projectId}` (written `P/`) unless noted. Every response is JSON with `Cache-Control: no-store`; failures are RFC 9457 problem details with a stable `code`.

## Request envelope
| Rule | Behaviour |
|---|---|
| Body | `application/json` only (415), ≤ 1 MiB (413), depth ≤ 16, camelCase exact names, unknown or duplicate members and mistyped values rejected (422). |
| `Idempotency-Key` | Required on every mutation (428). UUID or 16–64 `[A-Za-z0-9-]`. Same actor + route + key + identical body replays the original result; a different body returns 409 `idempotency_conflict`. Keys are per actor. |
| `If-Match` | Required on versioned updates (`"<version>"`): missing 428, malformed 422, stale 412. |
| Quotas | 100 governance mutations per actor per hour (stop and revoke exempt). Previews: at most 30 admitted evaluations per authenticated user in any rolling 60 seconds, across all projects and sessions (429 + `Retry-After`); see "Preview quota". |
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

## Canonicalization (SDM-CANON-1 as executed, SDM-CANON-2 since R02)
Two rule versions exist; digest prefixes (`SDM:<kind>:v1`) are unchanged.

- **SDM-CANON-1 as executed** — every record sealed before R02. The build ran with `InvariantGlobalization=true`, under which `string.Normalize(FormC)` is a silent no-op, so strings were written **verbatim**. Legacy records are verified only under these rules; their bytes and digests are never rewritten.
- **SDM-CANON-2** — identical except that string values are really NFC-normalized (ICU globalization, `InvariantGlobalization=false`). Property names are written verbatim in both. NFC, not NFKC.
- **Version awareness.** Proposal documents declare `"canonicalization":"SDM-CANON-2"`; an absent marker means SDM-CANON-1 as executed. Integrity requires the stored text to be exactly canonical under its declared rules; unknown rule names, non-canonical bytes, or a CANON-2 claim over non-NFC text fail closed (`GRANT_DIGEST_MISMATCH` → grant invalidated; export `integrity_mismatch`), even when all stored digests are mutually consistent. Documents not declaring SDM-CANON-2 are incomplete (`LEGACY_CANONICALIZATION`) and can never be approved or exported as assignments; submit a new proposal.
- **Stored-field recomputation** (handoff checkpoint seal) uses SDM-CANON-1 as executed. Since R02 all ingress text is NFC (and checkpoint creation refuses to persist unless the seal re-verifies), so for new records this equals the SDM-CANON-2 bytes; a silently composed copy of legacy text no longer matches its seal and is refused.
- **Ingress.** `GovText` NFC-normalizes for real and rejects code points unassigned in the .NET runtime's Unicode tables. Every text field of a record (including handoff next action and evidence labels) passes through it.
- **Unicode version skew (accepted residual).** The unassigned check uses .NET's built-in tables (.NET 10: Unicode 16.0), while NFC is performed by the host's ICU (verified host: libicu 74, Unicode 15.1). For characters assigned in both, NFC is identical everywhere (Unicode normalization stability). A character new in Unicode 16.0 that carries a canonical decomposition, takes part in composition, or has a nonzero combining class could be left unchanged by an older ICU and decomposed by a newer one, so two such hosts could seal different text for it. Mitigation: deploy with an ICU at least as new as the runtime's Unicode version; the evidence records both versions. The skew is detectable but not enforced at startup.
- **Fail closed.** A known-answer probe at startup of the canonicalizer checks that NFC really composes; if not (invariant globalization or missing ICU), SDM-CANON-2 serialization, CANON-2 verification and text ingress throw `CanonicalizationUnavailableException` before any write (surfaced as an unhandled server error); SDM-CANON-1 verification of legacy records still works.
- **Culture independence.** All in-memory string ordering and comparison is ordinal; keys sort by UTF-16 code units; numbers and timestamps are invariant. Verified under tr-TR, de-DE, sv-SE, lt-LT, ja-JP, ar-SA, th-TH and invariant cultures.
- **Runtime requirement.** ICU (libicu) must be present on every host; without it the .NET runtime refuses to start rather than silently degrading. Setting `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT` is overridden by the built runtimeconfig (`System.Globalization.Invariant: false`); forcing invariant mode through a runtimeconfig override makes every governance write fail closed (verified in the G-INV evidence lane).

Canonical JSON: object keys sorted ordinally, no insignificant whitespace, strings emitted with relaxed escaping (NFC under SDM-CANON-2), integers only, timestamps UTC `yyyy-MM-ddTHH:mm:ss.fffffffZ` truncated to microseconds. `digest(kind) = sha256("SDM:<kind>:v1\n" + canonical UTF-8 bytes)`, lowercase hex. Kinds: `proposal`, `grant`, `requirement`, `inventory`, `policy`, `handoff`, `handoff-export`, `assignment-export`. Test vectors: evidence `CANONICALIZATION-VECTORS-R02.json`.

## Proposal document (schema 1)
Captured server-side at submission under the transaction: project (id, code, status, version), tasks (id, code, version, type, state, milestone and its state, requirement revisions with content digests, prerequisites), dependency-graph digest, bindings (exact repository, installation, account, external id, provider mode, ref, commit, tree, observation and association times, default branch, inventory digest), exact scope rules (expected blob/mode from the declared baseline), operation plans (operation, binding, target ref, gate codes), gates, policy assignments and digests, control epochs, prohibitions, `executionAllowed:false`, `inventoryAssurance:"Declared"`.

## Evaluation
Order of reason codes: `EMERGENCY_STOP, GRANT_REVOKED, GRANT_EXPIRED, GRANT_DIGEST_MISMATCH, PROJECT_INACTIVE, TASK_OR_REQUIREMENT_DRIFT, POLICY_DRIFT, CONTROL_EPOCH_DRIFT, REPOSITORY_ACCESS_LOST, BASELINE_UNVERIFIED, BASELINE_DRIFT, OPERATION_NOT_GRANTED, PROTECTED_BRANCH, SCOPE_VIOLATION, GATE_UNVERIFIED`. Decision: `PreviewAllowed` only with no reasons; any non-blocking reason → `Denied`; only `BASELINE_UNVERIFIED`/`GATE_UNVERIFIED` → `Blocked`. Previews run READ COMMITTED, are never cached or replayed, are audited, and return 200 even when denied. Observed material drift (different commit/tree, lost association, account or default-branch change) records one irreversible `MaterialDrift` revocation.

## Proposal snapshot (R01)
Stored schema stays `document_schema = 1`. R01 adds explicitly discriminated optional members; a document with `"snapshot":"complete-1"` carries the full approved content:
task `title`, `objective`, `milestoneCode`; requirement revision `requirementCode`, `title`, `body`, `criteria`; prerequisite `code`, `state`, `version`; binding `bindingIds` and the complete declared `inventory` (path/blob/mode, verified against `inventoryDigest` at capture and at export); `effectivePolicies` (project and per binding); `verificationRequirements`. The whole canonical document must fit 1 MiB (UTF-8) or the submission fails with 409 `proposal_too_large` before anything is written; nothing is truncated.

Legacy documents (no `snapshot`) keep their exact bytes and digests; nothing is backfilled. They are reported with drift warning `SNAPSHOT_INCOMPLETE`, cannot be approved (409 `snapshot_incomplete`), and their grants cannot produce an assignment export (409 `snapshot_incomplete`, reason listed); a new proposal is required.

## Exports
Schema 2, both `GET P/grants/{id}/assignment` (Owner only) and `GET P/handoffs/{id}/export` (Owner only):

| Member | Content |
|---|---|
| `banner` | `PLANNING EXPORT — NOT AN EXECUTION AUTHORIZATION`; non-active grants prefix `STALE/HISTORICAL — DO NOT EXECUTE · ` |
| `approved` (assignment) | Read only from the immutable complete snapshot and grant: tasks with approved text, milestone, exact requirement revisions and criteria, prerequisites as approved, bindings with full inventory (each entry `disposition`: `InScope:<kind>`, `Protected:HardProtected`, `Protected:Policy`, `Protected:OutsideScope`) and `protectedPaths`, scope, hypothetical operations, gates, effective policies, prohibitions, verification requirements, `executionAllowed:false` |
| `handoff` (handoff) | The immutable checkpoint; its snapshot digest is recomputed and must match (else 409 `integrity_mismatch`) |
| `current` | Labelled `CURRENT CONTEXT — live state at export time, not part of the approval`: grant status and reasons, unmet blockers, current task/prerequisite states with `changedSinceApproval`, active policy digest, latest architecture decisions of the project, this grant's checkpoints, next checkpoint (handoff: project, task and grant state) |
| `provenance`, `digestAlgorithm`, `schemaVersion`, `exportedAt`, `executionAllowed` | always present |
| `exportDigest` | see below |

All timestamps are SDM-CANON-1 UTC strings `yyyy-MM-ddTHH:mm:ss.fffffffZ` (seven fractional digits; database-sourced values are microsecond-precise); every member is always present (explicit `null`); arrays keep their documented order.

**Export digest.** `exportDigest = lowercase hex SHA-256("SDM:assignment-export:v1\n" | "SDM:handoff-export:v1\n" + canonical(body))`, where `body` is the complete returned JSON object with only the top-level `exportDigest` member removed, and `canonical` writes object members in ordinal key order at every level, arrays in order, explicit nulls, booleans, integers only (no fractions), strings with relaxed escaping. Duplicate keys and non-integer numbers are rejected. **Unicode (R02):** export digests use SDM-CANON-2 (`digestAlgorithm` starts with `SDM-CANON-2`): string values are NFC-normalized before hashing, so an independent verifier must NFC string values (not property names). Exports are computed fresh per request and never stored, so this does not alter any historical seal; stored digests inside the payload are reported as recorded. The digest is an integrity check binding the exact payload; it is **not a signature and not an authorization**. Proposal and grant digest algorithms are unchanged.

**Byte bound.** The final UTF-8 response body including the digest must be ≤ 1,048,576 bytes (`GovernanceJson.Options` serialization, which escapes non-ASCII as `\uXXXX`). Larger exports return 422 `export_too_large` with the computed size; no partial body, no success audit.

## Preview quota (R01)
Each preview takes a transaction-scoped PostgreSQL advisory lock `pg_advisory_xact_lock(0x53445051, key(userId))` (two-key namespace, never used by project, control, proposal or grant locks), re-samples the server clock after the lock is granted, counts this user's admitted evaluations (`governance.grant.evaluate` audits whose detail starts with `admitted `) with `created_at > now − 60 s` across all projects and sessions, and admits the request only below 30; the admitted audit is inserted in the same READ COMMITTED transaction. Rejections are audited as `governance.grant.evaluate.quota_rejected` and never count. Requests that fail validation or roll back (e.g. 404, 422, faults) are not admitted and not counted. Waiting is bounded by `SET LOCAL lock_timeout = '5s'`: a waiter that cannot obtain the lock in 5 s receives 503 `quota_busy` (SQLSTATE 55P03) and is not admitted; cancelling the request releases the lock with the transaction. Emergency stop and revocation do not take the quota lock and are never delayed by it.

Window boundary: an admitted evaluation counts while `created_at > now − 60 s` (exclusive); a row exactly 60 s old no longer counts.

Identity: the quota key is the user's immutable UUID (`user:{uuid}` actor). There is no rename path in the API; a user's quota cannot be reset by changing display name or email, and distinct users never share a count (a 32-bit key collision only serializes two users' previews, it never merges their counts).

Clock and topology assumptions: the window uses the application clock (`TimeProvider`), re-sampled after the lock, and the same clock stamps `created_at`; the counting therefore assumes one application clock source. The design assumes a single API node (or nodes with synchronized clocks); multi-node deployment with clock skew could admit up to the skew's worth of extra previews. This is documented, not enforced.

Failed previews: requests that fail validation, return 404, or roll back are deliberately not counted; an abusive caller can therefore generate failing requests without consuming quota. These are bounded by the general request pipeline and audited (`governance.grant.evaluate.not_found`), and accepted as residual risk for R01.

Event types: `governance.grant.evaluate` (admitted, detail prefix `admitted `), `governance.grant.evaluate.quota_rejected` (429), `governance.grant.evaluate.not_found` (404 before the lock). A 503 `quota_busy` (lock timeout) rolls back and is not audited; this is an accepted residual (R2-SEC-1) because it never admits a preview. The 5 s `lock_timeout` stays in force for the rest of the preview transaction.


User text is data only in every export.
