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
| `Observer__Mode` | must be `Synthetic` (default); anything else stops startup |
| `Security__AuthAttemptsPerMinute` | auth rate limit (per client address) |
| `Security__MfaAttemptsPerMinute` | MFA setup/verification limit per user (default 5) |
| `Sync__PollSeconds` | worker poll interval |
| `SDM_PROVISION_PASSWORD` | password for `provision-user` (never stored) |

## Commands
```bash
dotnet Shiva.DevOps.Api.dll migrate
dotnet Shiva.DevOps.Api.dll seed-synthetic
SDM_PROVISION_PASSWORD=... dotnet Shiva.DevOps.Api.dll provision-user owner@example.test Owner
ASPNETCORE_URLS=https://localhost:5443 dotnet Shiva.DevOps.Api.dll   # HTTPS required (Secure cookies)
dotnet Shiva.DevOps.Worker.dll
```
The owner must enrol TOTP MFA at first sign-in and store the recovery codes offline. Enrolment is one-time: setup (`POST /api/v1/auth/mfa/setup`) and enable are refused with 409 once MFA is on; recovery codes cannot be regenerated through the API in Phase 1.

## Tests
Set `SDM_TEST_PG_HOST`, `SDM_TEST_PG_PORT`, `SDM_TEST_PG_SUPERUSER`, `SDM_TEST_PG_SUPERUSER_PASSWORD`, `SDM_MIGRATOR_PASSWORD`, `SDM_APP_PASSWORD`, `SDM_BACKUP_PASSWORD` (and `SDM_PG_BIN` for pg_dump/pg_restore), then `dotnet test --project tests/Shiva.DevOps.Tests`. Each test creates and drops its own database.

## Backup and restore
`pg_dump -Fc` as `sdm_backup`; restore into a separate owned database with `pg_restore`; verify job and audit rows (covered by RecoveryTests, P01-T38).

## Synchronization outcomes (R01)
| State | Meaning |
|---|---|
| `Partial` + `incomplete_child_observation` | Some branch, PR or CI lists were partial. Earlier observations were kept and the affected repositories were marked `Stale`. |
| `Partial` + `not_modified_without_cache` | The provider answered 304 for data that was never cached. |
| `Failed` + `attempts_exhausted` | The job used all 3 attempts (retries or crashed workers). This is terminal; request a new sync. |

Audit events: `sync.job.exhausted`, `sync.lease.lost`, `sync.stale_write_rejected`.

## Session revocation
`POST /api/v1/auth/sessions/revoke` (Account → "Sign out all sessions") rotates the security stamp; all sessions end immediately.
