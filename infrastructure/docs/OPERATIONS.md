# Operations (local, synthetic mode)

## Database roles
Create an isolated PostgreSQL with roles `sdm_migrator` (owns schema `sdm`), `sdm_app` (DML via default privileges) and `sdm_backup` (read-only). `infrastructure/postgres/init-test.sql` does this using passwords from environment variables (`\getenv`).

## Isolated test database (PostgreSQL 18.7 via Compose)
Every execution owns its resources and touches nothing else:

```bash
export SDM_TEST_RUN_ID=$(date -u +%Y%m%d%H%M%S)-$(openssl rand -hex 4)   # unique per execution
export SDM_TEST_PG_PORT=55433                                             # pick a port, then check it:
python3 -I -c 'import socket,sys; s=socket.socket(); s.bind(("127.0.0.1",int(sys.argv[1]))); s.close()' "$SDM_TEST_PG_PORT" \
  || { echo "port in use - choose another"; exit 1; }
export SDM_TEST_PG_SUPERUSER_PASSWORD=$(openssl rand -base64 24) SDM_MIGRATOR_PASSWORD=$(openssl rand -base64 24) \
       SDM_APP_PASSWORD=$(openssl rand -base64 24) SDM_BACKUP_PASSWORD=$(openssl rand -base64 24)
docker compose -f infrastructure/compose.test.yml up -d --wait            # project: sdm-test-$SDM_TEST_RUN_ID
# ... run tests with SDM_TEST_PG_PORT and the passwords above ...
docker compose -f infrastructure/compose.test.yml down -v --remove-orphans  # removes only this project + its volume
```

- Compose refuses to start without `SDM_TEST_RUN_ID` and `SDM_TEST_PG_PORT`.
- The volume is project-scoped (`sdm-test-<run id>_pgdata`), and every resource carries `nl.shivacomputers.sdm.test-run=<run id>`.
- The port is bound to 127.0.0.1 only.
- Never use `docker system prune`, `docker volume prune` or another project's name. To find leftovers from *your* run: `docker ps -a --filter label=nl.shivacomputers.sdm.test-run=$SDM_TEST_RUN_ID`.

Status: this Compose run has **not been executed** in the verification environment (no Docker daemon; D-18). All database evidence comes from a separate PostgreSQL **16.15** local cluster. Compatibility with 18.7 is expected but not yet verified.

Inside any server, each automated test creates and drops its own uniquely named database.

## Configuration (environment variables)
| Key | Purpose |
|---|---|
| `ConnectionStrings__SdmMigrations` | migrator role, used only by `migrate` |
| `ConnectionStrings__Sdm` | runtime role `sdm_app` |
| `Observer__Mode` | `Synthetic` (default) or `GitHub` (read-only GitHub App, needs `GitHub__Read__AppId`, `GitHub__Read__InstallationId`, `GitHub__Read__PrivateKeyPath`, `GitHub__Read__AllowedRepositoryIds__0`); anything else or incomplete settings stop startup |
| `Security__AuthAttemptsPerMinute` | auth rate limit (per client address) |
| `Security__MfaAttemptsPerMinute` | MFA setup/verification limit per user (default 5) |
| `Sync__PollSeconds` | worker poll interval |
| `SDM_PROVISION_PASSWORD` | password for `provision-user` (never stored) |

## Commands
```bash
dotnet Shiva.DevOps.Api.dll migrate
dotnet Shiva.DevOps.Api.dll seed-synthetic
dotnet Shiva.DevOps.Api.dll register-installation INSTALLATION_ID ACCOUNT_ID ACCOUNT_LOGIN [User|Organization]   # Observer__Mode=GitHub only
SDM_PROVISION_PASSWORD=... dotnet Shiva.DevOps.Api.dll provision-user owner@example.test Owner
ASPNETCORE_URLS=https://localhost:5443 dotnet Shiva.DevOps.Api.dll   # HTTPS required (Secure cookies)
dotnet Shiva.DevOps.Worker.dll
```
The owner must enrol TOTP MFA at first sign-in and store the recovery codes offline. Enrolment is one-time: setup (`POST /api/v1/auth/mfa/setup`) and enable are refused with 409 once MFA is on; recovery codes cannot be regenerated through the API in Phase 1.

## Tests
Set `SDM_TEST_PG_HOST`, `SDM_TEST_PG_PORT`, `SDM_TEST_PG_SUPERUSER`, `SDM_TEST_PG_SUPERUSER_PASSWORD`, `SDM_MIGRATOR_PASSWORD`, `SDM_APP_PASSWORD`, `SDM_BACKUP_PASSWORD` (and `SDM_PG_BIN` for pg_dump/pg_restore), then `dotnet test --project tests/Shiva.DevOps.Tests`. Each test creates and drops its own database.

## Backup and restore
`pg_dump -Fc` as `sdm_backup`; restore into a separate owned database with `pg_restore`; verify job and audit rows (covered by RecoveryTests, P01-T38).

### Post-restore governance procedure (SDM-P02, mandatory before the API is exposed)
`pg_restore --no-privileges` does not carry the runtime ACL. Append-only triggers are restored, but the privilege revokes must be re-applied, and restored grants must never become usable again. Run as `sdm_migrator`:

```sql
REVOKE UPDATE, DELETE, TRUNCATE ON sdm.requirements, sdm.requirement_revisions, sdm.approval_proposals, sdm.proposal_tasks,
    sdm.proposal_decisions, sdm.execution_grants, sdm.grant_scope_entries, sdm.grant_operations, sdm.grant_gates, sdm.grant_revocations,
    sdm.governance_policies, sdm.policy_assignments, sdm.architecture_decisions, sdm.handoff_checkpoints, sdm.audit_events FROM sdm_app;
REVOKE UPDATE, TRUNCATE ON sdm.governance_idempotency FROM sdm_app;
REVOKE DELETE, TRUNCATE ON sdm.governance_controls FROM sdm_app;
UPDATE sdm.governance_controls SET is_stopped = true, epoch = epoch + 1, version = version + 1,
    reason = 'post-restore stop: restored authority must be re-proposed', changed_by = NULL, changed_at = now();
```

Every restored grant then reports `Invalidated` (`CONTROL_EPOCH_DRIFT`) and every preview is denied (`EMERGENCY_STOP`). Resume only after review (recent Owner MFA sign-in); work continues through new proposals. Verified by `GovernanceRecoveryTests.RestoredGrantsRequireANewProposal` (P02-T52).

## Synchronization outcomes (R01, codes corrected in SDM-P02)
The earlier code `not_modified_without_cache` is retired and no longer emitted (corrected per SDM-P02-T59; synchronization source behaviour is unchanged).

| State | Meaning |
|---|---|
| `Partial` + `incomplete_child_observation` | Some branch, PR or CI lists were partial. Earlier observations were kept and the affected repositories were marked `Stale`. |
| `Partial` + `child_not_modified_unverified` | Branch, PR or CI lists were answered with an unsolicited HTTP 304. Phase 1 keeps no validator cache, so the last-known rows were kept unchanged, nothing was removed or invented, the repository was marked `Stale`, and freshness is unverified. |
| `Partial` + `inventory_not_modified_unverified` | The repository inventory itself was answered with an unsolicited 304. Nothing was removed, known repositories were marked `Stale`, and the job retries within its attempt budget. |
| `Failed` + `attempts_exhausted` | The job used all 3 attempts (retries or crashed workers). This is terminal; request a new sync. |

Audit events: `sync.job.exhausted`, `sync.lease.lost`, `sync.stale_write_rejected`.

## Session revocation
`POST /api/v1/auth/sessions/revoke` (Account → "Sign out all sessions") rotates the security stamp; all sessions end immediately.

## Governance (SDM-P02)
Governance is a local planning and approval record. It never executes, dispatches, publishes or merges anything and makes no external requests.

### Emergency stop and resume
- **Stop** (`POST /api/v1/projects/{id}/governance-control/stop` or `POST /api/v1/governance-control/stop` for all projects): Owner with MFA, `If-Match` with the current control version (a project without a control row uses version `"1"`), `Idempotency-Key`, a reason. No recent-session requirement, exempt from the mutation quota, idempotent when already stopped, never blocked by previews (previews run READ COMMITTED). New proposals are refused and every preview is denied (`EMERGENCY_STOP`).
- **Resume**: Owner with MFA signed in within the last 10 minutes, `acknowledged: true`, reason, `If-Match`. Resume increments the epoch; grants approved under an earlier epoch stay `Invalidated` (`CONTROL_EPOCH_DRIFT`) and need new proposals.
- Stop/resume/revoke and every denial are audited (`governance.control.stop`, `governance.control.resume`, `governance.grant.revoke`).

### Idempotency and uncertain outcomes
Every governance mutation needs an `Idempotency-Key`; retry an uncertain request (HTTP 503 `commit_outcome_unknown` or a lost response) with the **same** key and body. The server replays the committed result or performs the change once; it never retries after an unknown commit itself. A different body with the same key returns 409.

### Scope
Repository baselines and candidate inventories are owner declarations (`inventoryAssurance: Declared`), checked against the latest synthetic observation (commit, tree, freshness `Sync:StaleAfterMinutes`) but not independently verified. Unobserved remote changes, or changes that revert between observations, cannot be detected in this phase.

### Migration
`dotnet Shiva.DevOps.Api.dll migrate` (migrator role) applies `GovernanceFoundation` after `InitialFoundation`: 22 additive tables (38 application tables), append-only triggers, runtime-role revokes and the global control row. The initial migration is unchanged.
