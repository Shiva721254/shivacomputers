# SC-BMS — rules for everyone who writes code here (people and AI assistants)

## Tech stack (the owner's learned stack — do not swap)
- **Backend:** PHP 8.2+ (STRATO runs 8.5), strict types, PSR-4 / PSR-12, Composer.
- **Architecture:** MVC with layers **Controller → Service → Repository**, as in the Shiva Computers website and the
  Haarlem Festival project. Routing with FastRoute, middleware for auth, a small DI container, `View::render()` only
  for server pages; the app UI is a JSON API used by the frontend.
- **Database:** MySQL / MariaDB through PDO with prepared statements; schema in `backend/database/migrations/*.sql`.
- **Frontend:** Vue 3 (Composition API) + Vite + TypeScript.
- **Tests:** PHPUnit (unit + integration against a real MariaDB), Vitest for the frontend.

## Design principles
- **SOLID:** one reason to change per class; depend on interfaces (`I`-prefixed: `IJournalRepository`).
- **Layers:** controllers parse and respond; services hold business rules and transactions; repositories only run SQL.
  The domain (`src/Domain`, `src/Vat`, `src/Compliance`) has no I/O.
- **Accounting integrity:** money in integer cents; every entry balanced; gapless numbers per company; no deletes,
  corrections by reversal; locked periods; every change in the audit log; every query filtered by `company_id`.
- **Rules as data:** Dutch tax figures per year in `src/Rules/data/<year>.php`.

## SC-STD-001 (mandatory)
- Function/method/closure bodies ≤ 12 lines preferred, **≤ 15 maximum** (blank and comment lines excluded).
- No one-line tricks to stay under the limit; extract well-named private methods instead.
- Guard clauses, nesting ≤ 2 levels, ≤ 4 parameters where practical, named constants.
- Names say intent (`assertPeriodOpen`, `purchaseVatLines`); no `Manager`/`Helper`/`doStuff`.
- Check: `php tools/check-standard.php src tests` must print `SC-STD-001: OK`.
