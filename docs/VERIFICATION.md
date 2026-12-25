# Verification Policy, CI Matrix, and Local Test Commands

## 1. Verification policy

- During routine development, run targeted tests (single test file or filtered suite) to iterate quickly (`SC-STD-003`).
- Before opening a PR, run the affected area's full local test suite and report what you actually ran and the real result.
- Never claim that an unexecuted test passed.
- `infrastructure/` (SDM) and `sites/rescue-site/` have **no CI workflow** — always run their tests locally.
- Documentation-only PRs verify Markdown links, file paths, and `git diff` cleanliness, and explicitly disclose that code test suites were not run locally.

## 2. CI workflows (`.github/workflows/`)

Workflows live in the root `.github/workflows/`, triggered only by changes in their respective folders. Sub-folder `.github/` copies are kept for reference only and do not run. **No workflow deploys anything; deploys remain manual and owner-run.**

| Workflow | Runs on | Checks |
|---|---|---|
| `bookkeeping-ci.yml` | push to `main`/`develop`, PRs | PHPUnit (unit + integration vs. MariaDB 11), `SC-STD-001` checker, Vitest, `vue-tsc` + Vite build |
| `assist-site-ci.yml` | push to `main`, PRs | `composer validate`, PHP lint (8.2–8.5), PHPUnit (incl. release manifest suite), `releases.json` parse |
| `main-web-tests.yml` | push to `main`, PRs | PHPUnit on PHP 8.2 |
| `vps-hosting-ci.yml` | push to `main`/`develop`, PRs | VPS hosting config/script checks |
| `shiva-assist-ci.yml` | push to `main`, PRs; manual full run | Translations check, Release build, xUnit (manual full run: installer lab, x64/ARM64 publish, smoke scan) |
| `shiva-assist-release.yml` | manual / release trigger | Shiva Assist release packaging |
| `rescue-os-ci.yml` | push to `main`, PRs | .NET build (warnings = errors), tests, shellcheck |
| `usb-creator-ci.yml` | push to `main`/`develop`, PRs | .NET 10 Release build (warnings = errors), xUnit tests (`windows-latest`) |

## 3. How to run tests locally

```bash
# SC-BMS backend (PHP 8.3 with pdo_mysql, sodium, zlib)
cd products/bookkeeping/backend && composer install
vendor/bin/phpunit --testsuite unit
php tools/check-standard.php src tests          # must print "SC-STD-001: OK"
# Full suite incl. DB tests: set SCBMS_TEST_DSN / SCBMS_TEST_USER / SCBMS_TEST_PASSWORD

# SC-BMS frontend
cd products/bookkeeping/frontend && npm ci && npm test && npm run build

# SC-BMS whole app locally (Docker): see products/bookkeeping/docs/DEPLOY.md
cd products/bookkeeping && docker compose up -d --build

# Sites (each has its own composer.json; "composer test" = phpunit)
cd sites/assist-site && composer install && vendor/bin/phpunit
cd sites/main-web    && composer install && vendor/bin/phpunit
cd sites/rescue-site && composer install && vendor/bin/phpunit

# Shiva Assist (Windows only for WPF app; CI is the reference)
cd products/shiva-assist
python tools/check_translations.py
dotnet build ShivaAssist.slnx -c Release && dotnet test tests/ShivaAssist.Tests -c Release

# Rescue OS
cd products/rescue-os && dotnet build ShivaRescueOS.slnx && dotnet test ShivaRescueOS.slnx

# Shiva USB Creator (Windows for CLI; Core + Tests are cross-platform)
cd products/usb-creator && dotnet build ShivaUsbCreator.slnx -c Release && dotnet test tests/ShivaUsbCreator.Tests -c Release --no-build

# SDM (isolated PostgreSQL; env vars in infrastructure/docs/OPERATIONS.md)
cd infrastructure && dotnet tool restore && dotnet restore --locked-mode && dotnet build -c Release
dotnet test --project tests/Shiva.DevOps.Tests
cd frontend && npm ci && npm test && npm run typecheck && npm run build
```
