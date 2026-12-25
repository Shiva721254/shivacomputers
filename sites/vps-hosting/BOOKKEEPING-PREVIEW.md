# ShivaBoekhouding: isolated shared-VPS preview

Owner decision 21 December 2026: only synthetic data on this VPS. Dedicated VPS before the first real client, plus milestone F approval. Standalone app: [Shiva721254/boekhouding](https://github.com/Shiva721254/boekhouding). PR #34 merged to develop at b69da184bb6075e4d2359fc14d5e45d6a7ec5218. The legacy PHP bookkeeping app was removed from this monorepo on 22 December 2026.

## Before activation (owner-only)

- Both repositories need reviewed, green release PRs to main. Do not use the empty-server setup script on this VPS.
- Verify SSH as shiva, current running services, free RAM/disk, CPU headroom, backup recovery and DNS for both bookkeeping hostnames. App/database caps total 1792 MiB; these are not reservations. Stop if current services or image build need more headroom.
- Follow the standalone repository's deploy/setup-shared.sh and docs/DEPLOY.md to create the network and separate app stack. Verify the actual network subnet matches EDGE_SUBNET in the app's .env; only the app and Caddy may join. Check that the app and database report healthy without publishing ports. Do not log secrets or use real financial data.
- Keep the existing website preview username/hash configured (strong, owner-only credentials), and record baseline website health and Caddy configuration. The following commands are **not** to be executed by CI or automatically.

## Activate the edge

Once the released hosting revision is present in /srv/web/src, with its matching bin/lib.sh available, and the standalone app is healthy, execute from the host as shiva.

```bash
cd /srv/web/src/sites/vps-hosting
docker network inspect boekhouding-edge
# Refuse to continue if this isn't the expected network or its only member isn't the bookkeeping app.
touch /srv/web/config/boekhouding-edge.enabled
(
  source bin/lib.sh
  compose config --quiet
  compose up -d --no-deps caddy
  compose exec -T caddy wget -qO- --header 'Host: shivaboekhouding.nl' http://boekhouding-app:8080/api/v1/health
)
```

Caddy recreation may briefly interrupt existing sites. Schedule a maintenance window, check the existing sites immediately afterwards, and stop if any check fails. The marker ensures future site-deploy/site-rollback commands keep the extra network. Do not use a hosting revision predating this integration while the preview is enabled.

After DNS is ready, add the protected hostname. Do not use the unprotected Caddy snippet from the standalone repo on the shared VPS.

```bash
install -m 644 caddy/live/boekhouding-preview.caddy /srv/web/caddy/enabled/boekhouding-preview.caddy
(
  source bin/lib.sh
  compose exec -T caddy caddy validate --config /etc/caddy/Caddyfile
  compose exec -T caddy caddy reload --config /etc/caddy/Caddyfile
)
```

If validation/reload fails, remove the new enabled snippet, validate the original configuration and reload it; do not make further changes blindly.

## Acceptance and rollback

- Unauthenticated HTTPS request to shivaboekhouding.nl returns 401; authenticated health returns 200 with ok:true. Use browser or interactive curl authentication, never credentials in Git, logs, or command history. www redirects to the bare domain. Check noindex and valid certificate.
- Check every previously served website and its preview, confirm the database has no published port, and inspect that only Caddy and bookkeeping app are on boekhouding-edge. Test an encrypted backup and restoration and confirm independent off-server recovery before relying on backups.
- If any checks fail, disable preview: remove only /srv/web/caddy/enabled/boekhouding-preview.caddy, validate and reload Caddy while the marker is still present. Then remove only /srv/web/config/boekhouding-edge.enabled and recreate Caddy using the base compose config (the same sourced lib.sh compose helper). Verify the existing websites. Leave app data and encrypted backups intact.
- Later migrate using the standalone repo's dedicated-server mode; verify restore on new VPS, cut over DNS, and remove old preview/network only after owner approval. Do not accept real clients until security, privacy, backup and migration gates pass.

## Handover for AI agents

Continue feature work only in the standalone bookkeeping repo on develop, following its AGENTS.md. The website integration owns only an optional proxy edge and password-protected test route. Do not redesign application/database or merge to main, activate DNS, modify the VPS, or spend money without owner approval. Be token-efficient: inspect Git status and changed paths first; run targeted checks then required CI. Read current PR state before claiming readiness.
