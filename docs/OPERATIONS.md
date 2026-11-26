# Operations (local, synthetic mode)

## Database roles
Create an isolated PostgreSQL with roles `sdm_migrator` (owns schema `sdm`), `sdm_app` (DML via default privileges) and `sdm_backup` (read-only). `infrastructure/postgres/init-test.sql` does this using passwords from environment variables (`\getenv`); `infrastructure/compose.test.yml` runs it on postgres:18.7 (not executed in this environment, see D-07).

## Configuration (environment variables)
| Key | Purpose |
|---|---|
| `ConnectionStrings__SdmMigrations` | migrator role, used only by `migrate` |
| `ConnectionStrings__Sdm` | runtime role `sdm_app` |
| `Observer__Mode` | must be `Synthetic` (default); anything else stops startup |
| `Security__AuthAttemptsPerMinute` | auth rate limit |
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
The owner must enrol TOTP MFA at first sign-in and store the recovery codes offline.

## Tests
Set `SDM_TEST_PG_HOST`, `SDM_TEST_PG_PORT`, `SDM_TEST_PG_SUPERUSER`, `SDM_TEST_PG_SUPERUSER_PASSWORD`, `SDM_MIGRATOR_PASSWORD`, `SDM_APP_PASSWORD`, `SDM_BACKUP_PASSWORD` (and `SDM_PG_BIN` for pg_dump/pg_restore), then `dotnet test --project tests/Shiva.DevOps.Tests`. Each test creates and drops its own database.

## Backup and restore
`pg_dump -Fc` as `sdm_backup`; restore into a separate owned database with `pg_restore`; verify job and audit rows (covered by RecoveryTests, P01-T38).

## Session revocation
`POST /api/v1/auth/sessions/revoke` (Account → "Sign out all sessions") rotates the security stamp; all sessions end immediately.
