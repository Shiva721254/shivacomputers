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

## Rules for this repo

- **One folder per area.** A new product goes in `products/<name>/` and a new site in `sites/<name>/`. Don't create a new repository for it.
- **Never commit secrets.** `.env` files, keys and passwords stay out of git. Commit an `.env.example` instead.
- **Commit messages name the area**, for example `rescue-os: add disk check`.
- This repo is **private**. Shiva Assist was public before the merge, so publish releases from a separate public repo if needed.
