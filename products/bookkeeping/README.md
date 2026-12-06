# SC-BMS — bookkeeping for Dutch ZZP businesses

Multi-company bookkeeping app by Shiva Computers. Design: *SC-BMS v3 — Product design for a Dutch ZZP bookkeeping app* (Claude project doc).
Will run at `boekhouding.shivacomputers.nl`. Real bookkeeping for Shiva Computers starts 1 January 2027.

## Status: live (release of 6 Dec 2026)

Running at boekhouding.shivacomputers.nl. Screens: dashboard, companies, contacts, invoices and credit notes (with e-mail), purchases with receipt uploads, bank, hours (urencriterium), reports and journal CSV export, VAT return ready for filing, settings. Real bookkeeping starts 1 January 2027. Deploy: `tools/deploy.ps1`, run by the owner (see [docs/DEPLOY.md](docs/DEPLOY.md)).

Rules for contributors: [AGENTS.md](AGENTS.md).

| Part | Where | What it does |
| --- | --- | --- |
| Money | `src/Domain/Money.php` | Exact euro amounts in cents, VAT rounding half away from zero |
| Periods & filing | `src/Domain/Period.php`, `FilingFrequency.php` | Monthly, quarterly **and** yearly btw-aangifte, with deadlines |
| Double entry | `src/Domain/Journal*.php`, `src/Services/JournalService.php` | Balanced entries, per company, gapless numbers, locked periods, reversals, audit log, one transaction |
| Database | `database/migrations/001_initial_schema.sql`, `src/Repositories/` | Companies, users, accounts, contacts, journal, period locks, documents, audit log; PDO repositories behind `I` interfaces |
| Chart of accounts | `src/Domain/ChartOfAccounts.php` | Dutch default (RGS-style) |
| Posting rules | `src/Posting/PostingService.php` | Sales invoice, purchase (incl. reverse charge / EU / non-EU), customer payment |
| BTW codes | `src/Vat/VatCode.php`, `VatRubriek.php` | Each code → rate, rubriek, invoice note |
| BTW-aangifte | `src/Vat/VatReturnCalculator.php`, `VatReturn.php` | Return built from the ledger; whole-euro form figures |
| Tax rules per year | `src/Rules/data/2026.php`, `2027.php` | Zelfstandigenaftrek, MKB-winstvrijstelling, urencriterium, KOR, suppletie |
| Compliance | `src/Compliance/*` | Invoice requirements, suppletie advice (EUR 1,000 / 8 weeks), KOR monitor, urencriterium tracker |

## Run the tests

```
cd products/bookkeeping/backend
composer install
vendor/bin/phpunit --testsuite unit
php tools/check-standard.php src tests
```

Database tests need a MySQL/MariaDB test database:

```
SCBMS_TEST_DSN="mysql:host=localhost;dbname=scbms_test;charset=utf8mb4" SCBMS_TEST_USER=scbms SCBMS_TEST_PASSWORD=... vendor/bin/phpunit
```

## API (step 2)

All under `/api`, JSON. Login is two steps (password, then authenticator code); a user without 2FA sets it up at the
first login. Every change needs the `X-CSRF-Token` header returned after login. Company routes check membership.

| Method | Path | What |
| --- | --- | --- |
| POST | `/api/auth/login`, `/api/auth/totp`, `/api/auth/logout` | Login with 2FA, lockout after 5 wrong attempts in 15 min |
| GET / POST | `/api/companies` | My companies / register a company (default Dutch chart of accounts) |
| GET | `/api/companies/{id}/dashboard` | Bank, receivables, open invoices, btw to reserve, profit year-to-date, next btw deadline |
| GET / POST | `/api/companies/{id}/contacts` | Customers and suppliers |
| GET / POST | `/api/companies/{id}/invoices` | List / issue an invoice (checked, numbered `YYYY-NNNN`, booked; "btw verlegd" added automatically) |
| GET / POST | `/api/companies/{id}/purchases` | List / book a receipt or supplier invoice |
| GET | `/api/companies/{id}/vat?date=YYYY-MM-DD` | Btw-aangifte for the company's own frequency (monthly / quarterly / yearly) |
| POST | `/api/companies/{id}/vat/filed` | Mark filed: locks the period |

First user: `php bin/console.php migrate`, then `php bin/console.php create-user you@example.nl`.

## Next

Phase 1 step 3: Vue 3 screens (login, dashboard, invoices, receipts, btw). Then Docker for local testing and deployment.
