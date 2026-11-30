# Launch runbook — Option B (release folder + docroot switch)

STRATO deploy user `stu12140794` is SFTP-only (no SSH), so releases are uploaded
to a new sibling folder and activated by switching the domain's target folder in
the STRATO panel. The old folder stays untouched as the rollback.

## Layout on STRATO (`/Shivacomputers/`)

| Folder | Role |
|---|---|
| `shivacomputers-live/` | Current (old) release. Rollback target. Do not change. |
| `shivacomputers-release-YYYYMMDD/` | New release (upload of the release package). |
| `shivacomputers-storage/` | Shared private storage: `app.key`, rate limits, `unsent/` messages. Survives every release. |

`config/app.php` uses `../shivacomputers-storage` automatically when that folder
exists next to the release folder; otherwise it uses the release's own `storage/`.

## Steps

1. **Backup reference:** note the latest BackupControl snapshot time.
2. **Shared storage (first release only):** the folder must be **created by PHP**,
   not in the file manager or by SFTP (a folder made there has another owner and
   PHP cannot write in it: Contact gives HTTP 500). Let the release run once so it
   creates its own `storage/`, then **move** that folder to `/Shivacomputers/` and
   rename it `shivacomputers-storage`. Upload `shared-storage.htaccess` into it as
   `.htaccess`. Later releases find the folder automatically. (Done 30 Nov 2026.)
3. **Upload:** unpack the release package and upload its contents to
   `/Shivacomputers/shivacomputers-release-YYYYMMDD/` (contains `.htaccess`,
   `public/`, `src/`, `vendor/` …).
4. **Pre-check via technical host** (status only):
   - `http://59923623.swh.strato-hosting.eu/Shivacomputers/shivacomputers-release-YYYYMMDD/public/` → 200, new design
   - `…/shivacomputers-release-YYYYMMDD/config/app.php` → 403
   - `…/shivacomputers-storage/app.key` → 403
5. **Switch:** STRATO panel → Domains → shivacomputers.nl → target folder
   `/Shivacomputers/shivacomputers-release-YYYYMMDD/public`.
6. **Smoke test:** `/en`, `/nl`, `/en/services`, `/en/contact` (send one test
   message), `/en/privacy`, `/robots.txt`, `/sitemap.xml`; HTTPS works.
7. **Messages check:** compare `shivacomputers-live/storage/unsent/` with the
   shared folder; move any file written during the switch.
8. **Git:** PR `develop` → `main`, tag `website-YYYYMMDD`.

## Rollback

Switch the target folder back to `/Shivacomputers/shivacomputers-live/public`.
Do not overwrite `shivacomputers-storage/`.

## shared-storage.htaccess

```
# Private storage: never served.
<IfModule mod_authz_core.c>
    Require all denied
</IfModule>
<IfModule !mod_authz_core.c>
    Order deny,allow
    Deny from all
</IfModule>
```
