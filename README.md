# Shiva Rescue OS: product page

Public, bilingual (NL/EN) product page for **Shiva Rescue OS** at **rescue.shivacomputers.nl**.

It is a small PHP 8.2+ site in the same style as the main Shiva Computers website: no database, no JavaScript,
no cookies, no forms and no external assets. Contact and privacy links go to the main website, so this
subdomain does not process any personal data.

The page describes the product honestly as **in development**. The scan example is labelled as fictional, and
features are marked "first version" or "next version", in line with the product development plan (SC-RO-PDP v2.0).

## Run locally

**Docker** (recommended):

```bash
docker compose up --build -d
```

Open http://localhost:8082 (redirects to `/en`, the default language) or http://localhost:8082/nl. Stop with `docker compose down`.

**PHP CLI** (without Docker):

```bash
php -S localhost:8082 -t public public/index.php
```

## Tests

```bash
composer install
vendor/bin/phpunit
```

The tests cover routing, redirects, 404 handling, security headers, HSTS, the phone setting, the absence of
scripts/forms/external assets, the "in development" labels, and that Dutch and English translations have the same structure.

## Routes

| Path | Result |
|---|---|
| `/` | 302 to `/en` (default language; change `default_language` in `config/app.php`) |
| `/en`, `/nl` | Product page |
| `/nl/`, `/en/` | 301 to the path without a slash |
| `/{lang}/contact` | 302 to `https://shivacomputers.nl/{lang}/contact` |
| `/{lang}/privacy` | 302 to `https://shivacomputers.nl/{lang}/privacy` |
| anything else | 404 (not indexed) |

## Configuration

Set in `config/app.php`, or override with environment variables:

| Variable | Default | Purpose |
|---|---|---|
| `APP_ENV` | `production` | `development` disables HSTS |
| `APP_URL` | `https://rescue.shivacomputers.nl` | Canonical and `hreflang` links |
| `MAIN_SITE_URL` | `https://shivacomputers.nl` | Contact, privacy and footer links |
| `BUSINESS_PHONE` | not set | When set, shows a "Call us" button |

On STRATO, where environment variables are usually not available, change the defaults in `config/app.php`.

## Project structure

```text
public/          Web root: index.php, .htaccess, CSS, favicon, robots.txt, sitemap.xml
src/             App (router + security headers), PageController, Translator, View, Response
views/           layout.php, home.php, 404.php, partials/icon.php
translations/    nl.php, en.php (all page text)
config/app.php   Settings
tests/           PHPUnit tests
```

All text lives in `translations/`. Change wording there, never in the views.

## Deploy to the subdomain on STRATO

1. In the STRATO panel, create the subdomain **rescue** under shivacomputers.nl.
2. Upload the project with **SFTP** to its own folder, for example `/rescue-site/`. Do not upload `vendor/` or `tests/`.
3. Point the subdomain's target directory to **`/rescue-site/public`**. This keeps `src/`, `config/`,
   `views/` and `translations/` outside the web root.
4. Set PHP 8.2 or newer for the subdomain, and activate an SSL certificate for `rescue.shivacomputers.nl`.
   Check in the panel that your package covers SSL for subdomains.
5. Test `https://rescue.shivacomputers.nl` (should go to `/en`), `/en`, `/nl`, `/nl/contact`, a 404 page, and that
   `https://rescue.shivacomputers.nl/../config/app.php` is not reachable.
6. Check the security headers, for example with `curl -I https://rescue.shivacomputers.nl/nl`.

If the subdomain cannot target the `public/` folder, do **not** upload the whole project into a public directory.
Restructure first, as described in the main website's README.

## Before going live

- [ ] Main website has `/nl/contact`, `/en/contact`, `/nl/privacy` and `/en/privacy` live (this site links there).
- [ ] Wording reviewed by a native Dutch speaker.
- [ ] Status dates on the page still match the current roadmap.
- [ ] Optional: business phone number set.
- [ ] Optional: link to `rescue.shivacomputers.nl` from the Services page on the main website.
