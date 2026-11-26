# Requirements activated in Phase 1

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
