# Requirements activated in Phase 1 and Phase 2

Only the Phase 1 portions below are implemented. Parent requirements are **not** claimed as fully implemented.

| Group | Phase 1 portion | Scenarios |
|---|---|---|
| FR-IAM01–08 | Provisioned accounts, no registration, sessions with sliding/absolute timeout, revocation, TOTP MFA + recovery codes, roles, CSRF, audit of identity events | T09–T16, T37 |
| FR-GH01–06, 08–10 | Read-only observer port; synthetic provider; fixture-tested real adapter (allowlisted origin/paths, pagination, error mapping); stable identity by external ID; inventory completeness rules; CI observations | T17–T18, T21–T28, T32 |
| FR-PM01–02 | Internal projects and repository associations with optimistic concurrency | T10–T12, T20–T23, T33 |
| FR-WF01–06 | Durable jobs, outbox, leases, fencing, bounded retry, recovery | T22, T27–T31, T38 |
| FR-SE01–04 | Authentication, authorization, CSRF, provider boundary, audit | T09–T18, T37 |
| FR-KM01, 05 | Repository documentation and continuation handoff | T39 |
| NFR-09, 13, 19, 22 | Boundary safety, stale-data marking, recovery, backup/restore, no external operations | T17–T18, T28–T31, T38–T40 |
| UX-01, 04–08, 10 | Desktop and mobile layouts, keyboard use, synthetic labelling, accurate failure display | T32–T36 |

## Phase 2 (SDM-P02-SPEC-001 rev 1.0, P02-F01–F24)
| Group | Phase 2 portion | Scenarios |
|---|---|---|
| F01–F04 Planning | Milestones (Draft/Active/Closed/Cancelled), requirements with immutable revisions, Planning/Execution tasks, dependencies with whole-graph cycle checks, requirement links | P02-T01–T04, T27 |
| F05–F06 Baselines | Declared repository baselines bound to exact synthetic observations (repository, installation, account, ref, commit, tree, freshness) within the project | P02-T05, T06, T21 |
| F07–F10 Scope | Exact create/modify/delete rules, path safety, collisions, protected paths and refs | P02-T07–T10, T19, T20 |
| F11–F15 Approval | Canonical digest, immutable proposals (≤ 20 tasks), human Owner MFA recent-session approval, reject/withdraw, expiry | P02-T11–T16, T41 |
| F16–F19 Grants and policy | Immutable grants and projections, revocation, material drift, previews (never execution), policy revisions/assignments, emergency stop and epochs | P02-T17–T22, T28, T35, T39, T40, T42 |
| F20–F24 Knowledge | Architecture decision chain, risks, handoff checkpoints, assignment and handoff exports | P02-T25, T26, T47–T49 |
| Cross-cutting | Audit, durability, ACL/triggers, composite FKs, concurrency, failure injection, idempotency, limits, access isolation, migration, restore, UI, performance, scope | P02-T23, T24, T29–T38, T43–T46, T50–T60 |

Not implemented (Phase 3+): execution acceptance, agent dispatch, verified candidates, independent review ingestion, CI binding, live providers.
