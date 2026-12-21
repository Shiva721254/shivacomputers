# STRATO VPS runbook (formerly Home-server runbook) — Shiva DevOps Manager (SDM-P04-F06)

Status: **package ready, not deployed.**
- **Owner decision (21 Dec 2026):** The planned home server is retired; SDM runs on the **STRATO Linux VPS** (`31.70.201.179`, Ubuntu 26.04, Docker) as its own isolated Compose project (`sdm`, e.g. `docker compose -p sdm -f deploy/compose.yml --env-file deploy/.env up -d --build`). It shares **no networks, volumes, or Caddy routes** with `shiva-web` and stays reachable **only over an SSH tunnel** to `127.0.0.1:8080` (never exposed on public ports 80/443).
- *(Historical note, 2 Dec 2026: originally planned for a future home server because STRATO shared webspace cannot run .NET, PostgreSQL, and a background worker; superseded by the STRATO VPS.)*

## What runs
| Service | Role | Network |
|---|---|---|
| `postgres` (18.7) | database; roles `sdm_migrator`, `sdm_app`, `sdm_backup` created by `deploy/postgres/init.sql` | internal only |
| `migrate` | one-shot schema migration with the migrator role | internal only |
| `api` | web app + API on port 8080, published on 127.0.0.1 only | internal + outside |
| `worker` | sync, execution runner, mirror sync, delivery | internal only, internet **only through `egress`** |
| `egress` (squid) | CONNECT proxy; allows only github.com, api.github.com, codeload.github.com, NuGet and npm | internal + outside |
| `backup` | daily `pg_dump` with the read-only backup role, kept 14 days | internal only |

The `internal` network has no route to the internet. Containers run as a non-root user with a read-only root filesystem, no capabilities and `no-new-privileges`.

## Requirements
Linux host (Ubuntu Server LTS recommended), Docker Engine with the Compose plugin, ≥ 2 CPU cores, ≥ 4 GB RAM, ≥ 40 GB disk. A reverse proxy with TLS in front of port 8080 (for example Caddy), because sign-in cookies are `Secure`.

## First installation
```bash
git clone https://github.com/Shiva721254/shivacomputers.git && cd shivacomputers/infrastructure
cp deploy/.env.example deploy/.env && chmod 600 deploy/.env
# fill in the four passwords (openssl rand -base64 32) and SDM_HOSTNAME
docker compose -f deploy/compose.yml --env-file deploy/.env up -d --build
docker compose -f deploy/compose.yml --env-file deploy/.env ps        # all healthy, migrate exited 0
# create the owner account: the password is read from SDM_PROVISION_PASSWORD (typed hidden, never stored)
read -rsp "SDM password: " SDM_PROVISION_PASSWORD && export SDM_PROVISION_PASSWORD && echo
docker compose -f deploy/compose.yml --env-file deploy/.env run --rm -e SDM_PROVISION_PASSWORD api /app/api/Shiva.DevOps.Api.dll provision-user you@shivacomputers.nl Owner
unset SDM_PROVISION_PASSWORD
```
Sign in and enrol TOTP MFA; store the recovery codes offline. Without a reverse proxy yet, open SDM through an SSH tunnel: `ssh -L 8080:127.0.0.1:8080 <user>@<server>` and browse to **http://localhost:8080** (not 127.0.0.1; `AllowedHosts` is `localhost`). This works because `SDM_LOCALHOST_TUNNEL=true` (the default) treats requests addressed to localhost as HTTPS; set it to `false` once a TLS reverse proxy serves SDM on its own host name.

## Check that everything runs
Open **System** in the sidebar. It refreshes every 30 seconds and shows:
| Row | Green when | If not |
|---|---|---|
| Database | reachable | `docker compose ... logs postgres` |
| Worker | heartbeat in the last 2 minutes | `docker compose ... ps` / `logs worker` |
| Backups | newest `sdm-*.dump` younger than 26 hours | `logs backup`; "Not visible" means the backup folder is not readable by the API (harmless) |
| Disk | at least 10% free | clean up or add storage |
| Background queue | no failed messages | `logs worker` |
`GET /api/v1/system/status` returns the same as JSON (signed-in users only; no secrets or paths).

## Second account for reviews (decision A)
Integration needs an independent Accept. Create a second account (a Member, never an Owner) with its own e-mail and give it the **Auditor** role on the project:
```bash
docker compose ... run --rm -e SDM_PROVISION_PASSWORD api /app/api/Shiva.DevOps.Api.dll provision-user reviewer@shivacomputers.nl Member
docker compose ... run --rm api /app/api/Shiva.DevOps.Api.dll grant-membership reviewer@shivacomputers.nl <PROJECT_CODE> Auditor
```
`grant-membership` refuses owner accounts and duplicate memberships.
The reviewer signs in on their own device, enrols MFA and reviews candidates on the Executions page.

## Reading real GitHub (read-only, P05-F01)
SDM starts in **synthetic** mode (invented data). To let it read one real repository without any write right:
1. On GitHub create a **separate** GitHub App (for example `shiva-sdm-reader`): webhook off; repository permissions
   *Actions*, *Contents*, *Metadata* and *Pull requests* all **Read-only**, nothing else; installable only on your account.
   Generate a private key; install the App on **the chosen repository only**. The number at the end of the installation
   page URL (`https://github.com/settings/installations/<id>`) is the installation id.
2. Copy the key to the server outside the repository and give it to the container user (uid 10001):
   ```bash
   sudo mkdir -p /etc/sdm && sudo mv ~/github-read.pem /etc/sdm/github-read.pem
   sudo chown 10001:10001 /etc/sdm/github-read.pem && sudo chmod 400 /etc/sdm/github-read.pem
   ```
3. In `deploy/.env`: `SDM_OBSERVER_MODE=GitHub`, `SDM_GITHUB_READ_APP_ID`, `SDM_GITHUB_READ_INSTALLATION_ID`,
   `SDM_GITHUB_READ_REPOSITORY_ID` (numeric: `gh api repos/<owner>/<repo> --jq .id`) and
   `SDM_GITHUB_READ_APP_KEY_FILE=/etc/sdm/github-read.pem`. Startup stops if any of them is missing.
4. Apply and register the installation (account id = GitHub's numeric user id, `gh api users/<login> --jq .id`):
   ```bash
   docker compose -f deploy/compose.yml --env-file deploy/.env up -d
   docker compose -f deploy/compose.yml --env-file deploy/.env run --rm api /app/api/Shiva.DevOps.Api.dll register-installation <INSTALLATION_ID> <ACCOUNT_ID> <LOGIN>
   ```
5. In SDM, sync the new installation. The **System** page shows provider mode `GitHub`. The old synthetic installation
   stays listed; its syncs are refused locally (`PermissionDenied`) and never reach GitHub.

Undo: set `SDM_OBSERVER_MODE=Synthetic` and `up -d`; uninstall the App on GitHub to cut access at once.
Note: the write App below is a **different** App with its own installation. Mirror sync and delivery currently look up
"the" active GitHub installation of the account; before switching on writes, that lookup must pick the write App's
installation (follow-up for the write phase).

## Switching on the scripted agent and GitHub delivery (owner decisions)
1. `SDM_AGENT_MODE=Scripted` — the worker applies uploaded patches in isolated workspaces.
2. GitHub delivery: create a **separate** GitHub App with only *Contents: read & write* and *Pull requests: read & write*, install it on the chosen repository only, download its private key to the server (outside the repository, owned by uid 10001, `chmod 400`, as in the read-only section), then set `SDM_GITHUB_WRITE_MODE=Enabled`, `SDM_GITHUB_APP_ID`, `SDM_GITHUB_REPOSITORY_ID` (numeric) and `SDM_GITHUB_APP_KEY_FILE`.
3. Protect `main` on GitHub (branch protection, PR required). SDM never targets `main`, `master` or `release/*`, but the server-side rule is the second lock.
4. `docker compose ... up -d` to apply.

## First real delivery: dry run on a throw-away repository
Do this once before SDM delivers to a real project. Nothing in the tests talks to the real GitHub, so this is the live test.
1. On GitHub, create a **private** repository, for example `sdm-dry-run`, with a README so `main` exists. Add branch protection on `main` (pull request required).
2. Install the delivery GitHub App on **this repository only**, and set `SDM_GITHUB_REPOSITORY_ID` to its numeric id (`gh api repos/<owner>/sdm-dry-run --jq .id`).
3. In SDM, sync the installation, create a project for the repository, and plan one small task (for example "add DRYRUN.md") with `feature/sdm-dry-run` as the approved target ref.
4. Upload a prepared patch that only adds `DRYRUN.md`, approve the proposal, request the execution, let the reviewer account Accept it, then choose **Integrate**.
5. Watch **Executions → GitHub delivery**: Pending → Pushed → Delivered, with a pull request link. On GitHub, check that the branch has exactly one commit, the PR targets `main`, and nothing was merged.
6. Test the owner actions: start a second delivery with `SDM_GITHUB_WRITE_MODE=Off` (it waits) and **Cancel delivery**; it must show Cancelled and never push.
7. Close the PR, delete the branch and, when done, the repository. Record the result (date, PR link) in `docs/DECISIONS.md` or the acceptance record.

## Failed or unwanted deliveries
A delivery retries transient problems by itself (up to 5 attempts with growing waits). After that, or after a permanent error (for example `target_ref_exists`), it shows **Failed** with the reason.
- **Retry delivery** (owner, MFA sign-in within 10 minutes): the worker starts again with 5 fresh attempts. A commit that was already pushed is not pushed twice; the worker continues at the pull request. Blocked while an emergency stop is active.
- **Cancel delivery** (owner, reason required): the worker never picks it up again. A branch that was already pushed stays on GitHub; delete it there if it is not needed.
- Both buttons wait (`delivery_busy`) while the worker is processing that delivery; try again after a few minutes. Every action is in the audit log (`governance.delivery.retry` / `.cancel`).

## PostgreSQL 18.7 check
All automated tests so far ran on PostgreSQL 16. The first installation runs 18.7 from `deploy/compose.yml`; it passes when `migrate` exits 0 and **System** shows the database green. For a full test run on 18.7, follow "Isolated test database" in `OPERATIONS.md` on the home server, then run the test command from the root `AGENTS.md`.

## Updates
```bash
git pull && docker compose -f deploy/compose.yml --env-file deploy/.env up -d --build
```
`migrate` runs before `api` and `worker` start.

## Backup and restore
Backups land in `SDM_BACKUP_DIR` as `sdm-<UTC stamp>.dump`. Copy them off the server regularly. Restore into an empty database, then follow "Post-restore governance procedure" in `OPERATIONS.md` before the API is exposed:
```bash
docker compose ... stop api worker
docker compose ... exec -T postgres pg_restore --clean --if-exists --no-owner -U sdm_admin -d sdm < backups/sdm-<stamp>.dump
```

## Emergency
The red **Emergency stop** in the sidebar stops all executions and deliveries. To cut GitHub access completely: set `SDM_GITHUB_WRITE_MODE=Off` and `docker compose ... up -d worker`, then revoke the GitHub App's key on GitHub.

## Not verified yet
The images were not built during Phase 4 (container registries are not reachable from the build workspace); Compose syntax was validated. First installation on the home server is the build test, and also the first PostgreSQL 18.7 run (see above).
