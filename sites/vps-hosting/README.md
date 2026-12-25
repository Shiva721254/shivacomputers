# Website hosting on the STRATO VPS

Owner decision of 16 December 2026: the Shiva Computers websites move from STRATO webhosting to the STRATO VPS
(`31.70.201.179`, Ubuntu 26.04, Docker), next to SDM. Mail and the domain registrations stay in the STRATO
webhosting package. Architecture: *Shiva Computers and SannaSoft Website Architecture v2.4*, section 05.

## How it works

```text
visitor ──HTTPS──▶ Caddy (ports 80/443, Let's Encrypt) ──┬─ edge-main ───▶ main-web    (+ main-out → smtp.strato.de)
                                                         ├─ edge-assist ─▶ assist-site
                                                         └─ edge-rescue ─▶ rescue-site
SDM (compose project "sdm") shares nothing with this stack and stays reachable only through the SSH tunnel.
```

- **Caddy** is the only program that answers on ports 80 and 443. It gets and renews certificates, redirects HTTP to
  HTTPS and `www` to the bare domain, removes the `Server` header and sends each hostname to its own container.
  It does not trust `X-Forwarded-*` headers from visitors.
- **One container per site**, built from `site.Dockerfile`: Apache + PHP (`8.5` for `main-web`, `8.3` for product sites) as `www-data` on port 8080, read-only file
  system, no Linux capabilities, memory limit, health check, no access log (no visitor IP addresses are stored), and exact SHA `/release.txt` marker verified on every deploy.
- **One network per site**, shared only with Caddy, `internal` (no internet). Only `main-web` also has `main-out`,
  to send the contact form through STRATO's mail server with `msmtp` (PHP `mail()` → `msmtp` → `smtp.strato.de:465`).
- **Real visitor address**: Apache's `mod_remoteip` accepts `X-Forwarded-For` only from Caddy's fixed address on
  that network (`.2`; other containers get addresses from `.128` up), so the form's rate limit sees real visitors.
- **Data that survives deploys** lives on the VPS, outside the images: `main-web` storage (form key, rate limits,
  unsent messages), the Assist download files and both Assist manifests.

## Commands (owner, from the Windows PC)

```powershell
.\sites\vps-hosting\tools\site.ps1 deploy main-web       # latest main (or pinned sources/main-web.env) → build → check → keep/rollback
.\sites\vps-hosting\tools\site.ps1 deploy main-web -SourceRepo https://github.com/ShivaComputers-nl/shivacomputers-web.git -SourceCommit <40-char-sha>  # pinned standalone commit
.\sites\vps-hosting\tools\site.ps1 rollback main-web     # previous version again, under a minute, no DNS change
.\sites\vps-hosting\tools\site.ps1 go-live rescue-site   # real hostname on (after its DNS points at the VPS)
.\sites\vps-hosting\tools\site.ps1 go-dark rescue-site   # real hostname off again (together with a DNS rollback)
.\sites\vps-hosting\tools\site.ps1 status                # what runs, which commit, kept versions, disk
.\sites\vps-hosting\tools\publish-assist.ps1 -Artifact <folder>   # Shiva Assist release (RELEASE-STEPS step 8)
```

These call `/srv/web/bin/site-*` on the VPS over SSH. Deploys stay owner-run and only after the release PR
(`develop` → `main`) is merged. `site-deploy` refuses nothing by branch, but uses `main` unless `--ref` is given
(preview testing only).

## Layout on the VPS

| Path | Contents |
|---|---|
| `/srv/web/src` | Second clone of this repository (SDM keeps its own in `~/shivacomputers`), same read-only deploy key |
| `/srv/web/sources/<site>` | Optional isolated clone for a site deployed from a pinned standalone repository (see `sources/main-web.env.example`) |
| `/srv/web/bin` | `site-*` commands, refreshed by every successful deploy |
| `/srv/web/state` | `tags.env` (image tag per site), `<site>.history` (newest first; the last 5 images are kept) |
| `/srv/web/config` | `caddy.env`, `<site>.env`, `backup.pass` (owner-only, never in Git) |
| `/srv/web/caddy/enabled` | Live hostnames, added by `site-go-live` |
| `/srv/web/main-web/storage`, `msmtprc` | Form storage (owner `www-data`, mode 700) and the SMTP login (`root:33`, 640) |
| `/srv/web/assist-site/data`, `downloads` | Site manifest and release files (read-only in the container) |
| `/srv/web/backups` | Nightly encrypted backups (`shiva-web-backup.timer`, 03:30, 14 days kept) |

First install: `bash sites/vps-hosting/install.sh` as user `shiva` (asks for sudo). It never overwrites existing
settings or data, so it is safe to run again.

## Preview hostnames

`preview-main`, `preview-assist` and `preview-rescue.shivacomputers.nl` were retired on 21 December 2026: Caddy only
serves the hostnames enabled in `/srv/web/caddy/enabled`. The shared `(preview)` snippet and its login
(`PREVIEW_USER` / `PREVIEW_HASH` in `caddy.env`) stay, because the [bookkeeping preview](BOOKKEEPING-PREVIEW.md) uses them.

## Tests

```bash
bash sites/vps-hosting/tests/local-test.sh    # needs Docker, Composer and free ports 80/443; run as root (sets file owners)
```

It builds a fake `/srv/web`, deploys all three sites, switches the live hostnames on with Caddy's local
certificate authority and checks: pages over HTTPS, `www` and HTTP redirects, preview password, no `Server`
header, HSTS on the product sites, the real visitor address (and that a spoofed header from another container is
ignored), the automatic rollback after a broken deploy, `site-rollback`, the encrypted backup and `go-live --off`.
CI runs it in `.github/workflows/vps-hosting-ci.yml`, after shellcheck.

## Optional bookkeeping preview

For the separate .NET/PostgreSQL application, see [BOOKKEEPING-PREVIEW.md](BOOKKEEPING-PREVIEW.md). The optional Compose overlay and protected route remain disabled until explicitly enabled by the owner.

## Optional Janaki Dental preview

For the separate synthetic-only ASP.NET Core public website, see [JANAKI-PREVIEW.md](JANAKI-PREVIEW.md). The optional Compose overlay and protected route remain disabled until a separately reviewed owner-controlled activation.
