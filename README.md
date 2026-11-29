# Shiva Computers

Monorepo for everything built by Shiva Computers (KVK-registered, est. 2019): the websites, the Windows products, engineering notes and the DevOps infrastructure.

## Layout

| Folder | What it is | Imported from |
|---|---|---|
| `sites/main-web/` | shivacomputers.nl, a bilingual PHP 8.2 MVC website | `ShivaComputers-nl/shivacomputers-web` |
| `sites/assist-site/` | assist.shivacomputers.nl, the product site and update API for Shiva Assist | `ShivaComputers-nl/shiva-assist-site` |
| `sites/rescue-site/` | rescue.shivacomputers.nl, the product page for Shiva Rescue OS | `ShivaComputers-nl/shiva-rescue-site` |
| `products/shiva-assist/` | Shiva Assist, a read-only health check for Windows PCs | `ShivaComputers-nl/shiva-assist` |
| `products/rescue-os/` | Shiva Rescue OS, a diagnostics, repair and recovery framework | `ShivaComputers-nl/shiva-rescue-os` |
| `engineering/` | Engineering notes and standards | `ShivaComputers-nl/shiva-engineering` |
| `infrastructure/` | Shiva DevOps Manager (SDM), the private control plane | `Shiva721254/shivacomputers-devops-control-plane` |

Each folder keeps its own README, build setup and full commit history. The repos were imported with `git subtree`.

## How to open it
Double-click `shivacomputers.code-workspace`. VS Code shows each project as its own clearly named entry.

## Open work on branches
| Branch | What it holds | Next step |
|---|---|---|
| `local-work/assist-site` | Uncommitted assist-site work from the old local folder. It overlaps merged PR #1 | Compare with `main` and keep the better version |
| `local-work/main-web-deployment` | Deployment working copy of the main website (STRATO runbook, release docs) | Compare with `main` and merge what's needed |

## CI / GitHub Actions
The workflows live in the root `.github/workflows/`, one per project, and each runs only when its own folder changes:

| Workflow | Checks |
|---|---|
| `assist-site-ci.yml` | PHP 8.2 to 8.5 lint, tests, release manifest |
| `main-web-tests.yml` | PHPUnit |
| `shiva-assist-ci.yml` | Build, tests, installer lab and smoke scan on Windows |
| `rescue-os-ci.yml` | Build, tests and shellcheck |

**Deliberately not copied over** (they still run in the old repos):
- `main-web/deploy.yml`: deploys to the live server.
- `shiva-assist/release.yml`: Azure code signing.
- The Rescue OS ISO job: needs the `SHIVA_HASH_KEY` secret.

The copies inside each project's own `.github/` folder no longer run here; they are kept only for reference.

## Shared code
`shiva-nav/` (the shared navigation menu) is copied into each site on purpose, because each site is deployed separately. When you change it, change all three copies.

## Rules for this repo

- **One folder per area.** A new product goes in `products/<name>/` and a new site in `sites/<name>/`. Don't create a new repository for it.
- **Never commit secrets.** `.env` files, keys and passwords stay out of git. Commit an `.env.example` instead.
- **Commit messages name the area**, for example `rescue-os: add disk check`.
- This repo is **private**. Shiva Assist was public before the merge, so publish releases from a separate public repo if needed.
