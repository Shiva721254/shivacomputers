# Engineering

Documents, evidence and verification work for Shiva Computers releases. There is **no product code** here: code lives in `sites/` and `products/`.

| Folder | What it holds |
|---|---|
| `hosting/strato/` | STRATO hosting reviews (DNS, domain, webspace, PHP/cron, SFTP/SSH), dated 2026-11-29 |
| `deployment/evidence/` | Evidence for **SC-WEB-DEPLOY-001** (offline tests, acceptance register, checksums) |
| `deployment/packages/` | Packaged SC-WEB-DEPLOY-001 zip and its `.sha256` |
| `integration/evidence/` | Evidence for **SC-WEB-INTEGRATION-001** (CI runs, Linux runtime, Git ancestry) |
| `integration/verification/` | Verifier scripts and harness used to produce that evidence |
| `integration/review/` | Consolidated review evidence and its test scripts |
| `integration/packages/` | Packaged SC-WEB-INTEGRATION-001-R02 zips and their `.sha256` |

## Rules
- One folder per **work package** (`deployment`, `integration`, ...). A new package such as SC-WEB-XXX-001 gets its own folder with `evidence/` and `packages/` inside.
- Always store the `.sha256` file next to its zip.
- Never commit downloaded tools or caches (the old `tmp/` folder, `__pycache__`).

The deployment working copy of the main website, previously `deployment-work/`, is on the branch `local-work/main-web-deployment`.
