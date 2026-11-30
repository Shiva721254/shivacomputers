# SC-BMS — bookkeeping for Dutch ZZP businesses

Multi-company bookkeeping app by Shiva Computers. Design: *SC-BMS v3 — Product design for a Dutch ZZP bookkeeping app* (Claude project doc).
Will run at `boekhouding.shivacomputers.nl`. Real bookkeeping for Shiva Computers starts 1 January 2027.

## Status: Phase 0 — accounting core (no screens yet)

| Part | Where | What it does |
| --- | --- | --- |
| Money | `src/Domain/Money.php` | Exact euro amounts in cents, VAT rounding half away from zero |
| Periods & filing | `src/Domain/Period.php`, `FilingFrequency.php` | Monthly, quarterly **and** yearly btw-aangifte, with deadlines |
| Double entry | `src/Domain/Journal*.php`, `src/Posting/Ledger.php` | Balanced entries, per company, gapless numbers, locked periods, reversals instead of deletes |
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
vendor/bin/phpunit
```

## Next

Phase 1: database (MySQL on STRATO), API, and the first screens (dashboard, invoices, receipts, BTW).
