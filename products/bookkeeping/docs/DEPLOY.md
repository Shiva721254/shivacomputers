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
