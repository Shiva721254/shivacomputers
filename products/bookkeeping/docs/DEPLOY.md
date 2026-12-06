# SC-BMS — run locally and deploy

## 1. Local test (Docker Desktop)

```
cd products/bookkeeping
docker compose up -d --build
docker compose exec app php bin/console.php create-user you@example.com
```

Open http://localhost:8080, log in, and scan the 2FA code with your authenticator app.
The database lives in the `scbms-data` volume; `docker compose down -v` wipes it.

## 2. Build a release for STRATO

```
docker build --target release --output dist .
```

`dist/scbms/` now holds everything the server needs: PHP code, `vendor/`, and the built
frontend in `public/`. Tests and dev tools are left out.

## 3. Deploy to boekhouding.shivacomputers.nl (first time)

1. STRATO panel: create a MySQL database; note host, name, user, password.
2. STRATO panel: create subdomain `boekhouding.shivacomputers.nl`, SSL on.
3. Upload `dist/scbms/` by SFTP to `/scbms-releases/<date>/`.
4. Create `/scbms-releases/<date>/.env` from `.env.example` with the STRATO database values
   and `APP_ENV=production`.
5. Run the migrations and create the owner account (SSH: `php bin/console.php migrate`
   and `php bin/console.php create-user …`).
6. Point the subdomain's document root to `/scbms-releases/<date>/public`.

## 4. Updates

Upload a new release folder, copy the `.env` across, run `migrate`, then switch the
document root. The previous folder stays as an instant rollback.

## 5. Backups

What is backed up: the whole database (all companies, invoices, journal, hours), compressed and encrypted.
Receipts (photos/PDFs) live as files in `scbms/shared/documents`; `tools/backup.ps1` copies them too.

### One-time setup
1. Make a key: SSH in and run `cd scbms/current && php bin/console.php backup-key`.
2. Add to `scbms/shared/.env`:
   ```
   BACKUP_KEY=<the key from step 1>
   BACKUP_EMAIL=<an address outside shivacomputers.nl, e.g. your Gmail>
   ```
3. **Save the key in your password manager.** Without it a backup cannot be opened, by anyone.
4. Test once: `php bin/console.php backup`. The file appears in `scbms/shared/backups/` and the e-mail arrives.

### Every day, automatically
- **STRATO cronjob** (Kunden-Login → package → Verwaltung → Cron-Jobs; only on plans that have it), daily at 03:00:
  `cd $HOME/scbms/current && php bin/console.php backup`
- **If your plan has no cronjobs:** run `.\tools\backup.ps1` from Windows Task Scheduler, or by hand every week
  and before every VAT return. It makes a backup and downloads all backups and receipts to
  `Documents\SC-BMS backups`.

The server keeps the newest 30 backups. The e-mail copy is the one outside STRATO; keep those e-mails
(Dutch law: 7 years for the books).

### Restore
1. `php bin/console.php decrypt-backup scbms-YYYYMMDD-HHMMSS.sql.gz.enc` (needs the same `BACKUP_KEY`) → writes `….sql`.
2. Import it: `mysql -h <host> -u <user> -p <database> < file.sql`. This replaces the tables with the backup.
   Ask Claude first: restoring overwrites everything booked after the backup.
