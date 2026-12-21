# GitHub Copilot Instructions — Shiva721254/shivacomputers

Read and follow the repository root `AGENTS.md`, `docs/PROJECT_STATE.md`, `docs/NEXT_TASKS.md`, and `docs/standards/SC-STD-003.md` before making changes.

Because referenced files are not guaranteed to be loaded automatically, enforce these core rules at all times:

- **Git & approval boundaries:** Branch off `develop` and open PRs into `develop`. Never merge into `main`, deploy to STRATO (VPS or PowerWeb), delete branches/data, rotate secrets, or incur costs without explicit owner approval.
- **Resource efficiency (`SC-STD-003`):** Load only files relevant to the target project folder (`products/*`, `sites/*`, `infrastructure/`). Use targeted Git and `rg` commands; exclude `vendor/`, `node_modules/`, `bin/`, `obj/`, and `engineering/` archives.
- **Engineering standard (`SC-STD-001`):** Keep every new or modified method, function, closure, and test at ≤ 10 preferred / ≤ 12 existing / ≤ 15 absolute max physical body lines (no one-line compression). Enforce PHP 8.2+ `declare(strict_types=1)` / PSR-12 / `I`-prefixed interfaces, .NET 10 `TreatWarningsAsErrors`, and EN/NL parity (formal "u").
- **Area safety:** Never weaken SC-BMS accounting invariants, Shiva Assist read-only detection/consent, Rescue OS read-only customer-disk rules, or SDM `GitHub:WriteMode=Off` / independent-review rules.
- **Verification honesty:** Run the affected area's tests locally (see `docs/VERIFICATION.md`) before opening a PR and never claim unexecuted tests passed.
