# Shiva Assist · assist.shivacomputers.nl

Product website and public update API for **Shiva Assist**, the Windows diagnostic, repair and recovery application by Shiva Computers. Specification: *SC-SA-PRA v2.0, Product Requirements & Technical Architecture*.

Same architecture as the main website and `rescue.shivacomputers.nl`: PHP 8.2+ MVC, no Composer packages in production, no database, no JavaScript, no cookies. **English is the default language**; Dutch is available, and more languages can be added without code changes.

## Start locally

**Docker** (recommended):

```bash
docker compose up --build -d
```

Open http://localhost:8083 (redirects to `/en`) or http://localhost:8083/nl. Stop with `docker compose down`.
Ports: 8080 main website · 8081 remote support portal · 8082 rescue site · **8083 this site**.

**PHP CLI** (without Docker):

```bash
php -S localhost:8083 -t public public/index.php
```

## Pages and routes

| Route | Content |
|---|---|
| `/` | 302 → `/en` (the default language) |
| `/{lang}` | Home: hero with dashboard preview, approach, 12 checks, findings explained, two routes, safety, free promise, FAQ |
| `/{lang}/how-it-works` | Seven-stage journey, repair transaction, offline use |
| `/{lang}/emergency` | PC won't start: first steps, escalation ladder, recovery USB (planned), help today |
| `/{lang}/security` | Nine controls, privilege model, data inventory, "never" list, responsible disclosure |
| `/{lang}/pricing` | Free, Recovery and Pro tiers (provisional), promises, pricing FAQ |
| `/{lang}/download` | Release status from `data/releases.json`, system requirements, roadmap, how to verify a download |
| `/{lang}/contact`, `/{lang}/privacy` | 302 → main website (this site has no forms) |
| `/api/v1/health` | Service status (JSON) |
| `/api/v1/releases/latest?channel=stable\|preview` | Latest release for the desktop app's update check (JSON, RFC 9457 errors) |
| `/sitemap.xml` | Generated from the page list |

`{lang}` is any configured language (now `en`, `nl`). Everything else returns a 404 page in the right language (or a JSON problem for `/api/...`).

## Architecture

```
public/index.php ──► Kernel ──► Router ──► Controller ──► Response ──► SecurityHeaders
                       │                       │
                       │                       ├── PageController ──► View (layout + page + partials) ──► Translator
                       │                       ├── ApiController  ──┐
                       │                       └── SeoController     │
                       └── composition root ─────────────────────────┴──► ReleaseRepository (interface)
                                                                              └── JsonReleaseRepository ──► data/releases.json
```

| Folder | Responsibility |
|---|---|
| `src/Kernel.php` | Composition root, route table, error handling (500 page or problem JSON; details only in development) |
| `src/Http/` | `Request`, `Response`, `Router` (pattern matching only), `SecurityHeaders` (CSP, HSTS, etc.) |
| `src/Controllers/` | Pages, read-only API, sitemap. No HTML in controllers |
| `src/Releases/` | `Release` value object (validates every field), repository interface and JSON implementation |
| `src/I18n/`, `src/View/` | Translator (dotted keys, fails loudly on a missing key) and template renderer |
| `src/Pages.php` | **One list** of pages that drives routing, navigation, sitemap and tests |
| `views/` | `layout.php`, `pages/*.php`, `partials/*.php` (icons, app preview, page header, call to action) |
| `translations/` | One file per language (`en.php` is the reference). Each file also describes its own language: name, switch label, locale, date format |
| `data/releases.json` | Release manifest (empty until the first release) |

Design rules: templates escape all output with `$e()`; no inline styles or scripts (the CSP blocks them); controllers depend on the `ReleaseRepository` interface, so a database can replace the JSON file in stage 4 without touching pages or the API.

### Languages

English is the default (`default_language` in `config/app.php`). Visitors switch language with the globe link in the header; it keeps them on the same page. With two languages the switch is a single link; from three languages on it automatically becomes a menu.

**Adding a language**, for example German:

1. Copy `translations/en.php` to `translations/de.php` and translate every text. Set the `language` block in the new file: `name` (`Deutsch`), `switch_label` (`Diese Seite auf Deutsch anzeigen`), `locale` (`de_DE`) and `date_format`.
2. Add `'de'` to `languages` in `config/app.php`.
3. Run the tests. They check that the new file has exactly the same keys and list lengths as English, that config and files match, and every page then renders in German too. Routes, hreflang links, the sitemap and the language menu pick it up automatically.

### Adding a page

1. Add the slug to `Pages::ALL` (and to `Pages::NAVIGATION` if it belongs in the menu).
2. Create `views/pages/{slug}.php`.
3. Add `pages.{slug}` with `meta_title`, `meta_description`, `crumb`, `eyebrow`, `title`, `lead` to **every** translation file.

The tests then check the new page in every language automatically.

## Publishing a release

Add an entry to `data/releases.json`:

```json
{
  "schema": "shiva.assist.releases/1.0",
  "releases": [
    {
      "version": "1.0.0",
      "channel": "stable",
      "published": "2027-03-01",
      "minimumWindows": "10.0.19045",
      "architectures": ["x64"],
      "downloadUrl": "https://assist.shivacomputers.nl/files/ShivaAssistSetup-1.0.0.exe",
      "sha256": "<64 hex characters from Get-FileHash>",
      "sizeBytes": 52428800,
      "notes": { "nl": "Eerste versie.", "en": "First release." }
    }
  ]
}
```

Every field is validated: SemVer 2.0.0 version (no `+build` metadata) listed only once, `stable` or `preview` channel, a real `YYYY-MM-DD` date, a canonical `https://host/path` download URL on an **allowed host** (`DOWNLOAD_HOSTS`; no credentials, port, query, fragment, percent-encoding or dot segments), 64-character SHA-256, positive size, unique architectures, and notes keyed by two-letter language codes. Shipped releases need English and Dutch notes. The full contract, and the release gates that must be met before an entry is added, are in [`docs/RELEASE-DISTRIBUTION.md`](docs/RELEASE-DISTRIBUTION.md). One invalid entry makes the download page and API return an error instead of offering a wrong file. Run the tests after every change to the manifest. The file may be at most 1 MiB. The download page shows the newest `stable` release by SemVer precedence; a `preview` release is only mentioned, not linked.

## Configuration

Environment variables (defaults in `config/app.php`):

| Variable | Default |
|---|---|
| `APP_ENV` | `production` (use `development` locally to see error details) |
| `APP_URL` | `https://assist.shivacomputers.nl` |
| `MAIN_SITE_URL` | `https://shivacomputers.nl` |
| `RESCUE_SITE_URL` | `https://rescue.shivacomputers.nl` |
| `BUSINESS_PHONE` | empty (hides the call button), e.g. `+31612345678` |
| `RELEASES_FILE` | `data/releases.json` |
| `DOWNLOAD_HOSTS` | `assist.shivacomputers.nl,github.com,objects.githubusercontent.com` |

On STRATO, where environment variables may not be available, change the defaults in `config/app.php` instead.

## Tests

```bash
composer install
composer test
```

Test cases: every page in every language (status, canonical, hreflang, one `<h1>`, no inline styles or scripts), redirects, 404s and 405s, security headers and CSP, HSTS rules, no error details in production, no cookies, release validation (40 invalid-field cases: look-alike hosts, impossible dates, credentials, ports, queries, encoded or dot-segment paths, SemVer grammar), SemVer precedence, manifest size and shape limits, repository behaviour, manifest integrity (schema, duplicate versions, EN/NL notes on shipped releases), API responses, identical translation structure for every language, and a simulated third language to prove the language menu, routes and sitemap scale. CI runs them on PHP 8.2, 8.3, 8.4 and 8.5 (the modernization target).

## Deploying on STRATO

1. In the STRATO panel, create the subdomain **assist.shivacomputers.nl** and enable SSL for it. Check PHP ≥ 8.2.
2. Point the subdomain's document root to the project's **`public/`** folder. `src/`, `views/`, `translations/`, `config/` and `data/` must stay outside the web root.
3. Upload with SFTP (not `vendor/`, `tests/` or `.git/`). Check that `public/.htaccess` is present and URL rewriting works.
4. Test `/` (should go to `/en`), `/en`, `/nl`, every page, `/api/v1/health` and HTTPS. Confirm `/data/releases.json` returns 404.
5. Add `assist.shivacomputers.nl` to the main website's navigation or footer when you want it to be found.

## Before going live: content to confirm

- **Privacy statement** on the main site must cover Shiva Assist before accounts or uploads exist (the security page links to it).
- **Responsible disclosure**: the security page promises no legal action against good-faith researchers and compliance with the EU Cyber Resilience Act reporting duty. Confirm you want to make these commitments.
- **Pricing** is marked provisional; the 14-day withdrawal and VAT statements follow EU and Dutch consumer law but should be checked when prices are set.
- **Windows 10 support date** (12 October 2027, consumer ESU) should be checked again before launch.
- **Roadmap stage**: the download page highlights stage 1. Update `$current` in `views/pages/download.php` as work progresses.
- The dashboard preview uses fictitious numbers and is labelled as such.
