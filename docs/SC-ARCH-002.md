# SC-ARCH-002 — Shiva Computers Modular Monorepo Consolidation

**Revision:** 0.1 (draft for independent review)  
**Date:** 26 December 2026  
**Owner:** Shiva Lamichhane  
**Scope:** Read-only reconnaissance and architecture proposal only. The owner approved starting the audit and preparing this document, not migration, archive, deletion, release, or deployment.  
**Target:** `Shiva721254/shivacomputers` (private).

## 1. Executive decision

Consolidate active computer-support development in the existing modular monorepo. Keep product areas in permanent directories and use temporary feature branches off develop, with reviewed PRs to develop and separately owner-approved releases to main. Do not start a new monorepo, squash historical imports, overwrite a newer module with an older tree, change repository visibility, or archive any source yet.

Retain the existing `sites/` naming and paths rather than moving to the previously illustrated websites/ layout. This intentionally minimizes changes to deployment pins, workspaces, workflows, tests and documentation. Any future renaming requires an independent impact review. Keep SannaSoft, ShivaComputers.org and the independent Boekhouding, Healthcare, Janaki Dental, Edu-NPL, standards and project register outside the consolidation. SDM and VPS hosting are existing separately governed operational concerns; preserve their folders and their dedicated release/approval boundaries. Do not migrate their standalone repository as part of this mandate.

## 2. P00-A — observed remote evidence

GitHub connector verified default refs, enumerated all returned branch pages, checked open PRs, and compared selected source SHAs against the exact target develop SHA. Branch inventory is a point-in-time snapshot BEFORE creation of this documentation branch. The current docs' develop reference 766944f is stale relative to the independently fetched develop ref **0526dff899d18e0b3f0643ec6d99e8ac1cd418c5**. Main is **009f0e6ebd1b01eb71968423df329fdea3da436e**. The previously documented live source remains cb531cd, not independently reverified here. The standalone main-web production-source pin is documented; no live inspection or changes were performed.

| Repository | Default ref | Exact observed SHA | Branches | Open PRs |
|---|---|---|---:|---:|
| Shiva721254/shivacomputers | main | `009f0e6ebd1b01eb71968423df329fdea3da436e` | 24 | 0 |
| ShivaComputers-nl/shivacomputers-web | main | `e2449d3ab1ee2730954d12b61786c3509a4dae25` | 18 | 0 |
| ShivaComputers-nl/shiva-assist | main | `4614c77d87eafcad44deaeb0b7d07e171e6aade2` | 2 | 1 |
| ShivaComputers-nl/shiva-assist-site | master | `ef0424f3ee3641c75c4bef2f7afd8ab5ea398a6e` | 2 | 0 |
| ShivaComputers-nl/shiva-rescue-os | main | `e689f0769ea4be1e76ecb49226b31e00b455d2ad` | 1 | 0 |
| ShivaComputers-nl/shiva-rescue-site | main | `d6e7090075d2ad2ca12020deb039a241bf1899df` | 2 | 0 |

**Totals: six repositories, 49 branch names across them, one open PR.** Branch counts are counts of refs across repositories, not unique feature initiatives. Standalone main-web develop: `49d54bf4f4b6ee89f03dea294eb8ac956e7995e2`. Open Assist PR #1: [review](https://github.com/ShivaComputers-nl/shiva-assist/pull/1), source `codex/software-inventory` (55 commits), head `625382af1c65c1ceb32c5297ecabe20bcfa15c3e`; base `4614c77d87eafcad44deaeb0b7d07e171e6aade2`.

### 2.1 Origin ancestry checks against exact develop

| Origin evidence | Result | Interpretation |
|---|---|---|
| Assist main | Ahead 395, behind 0, merge-base equals original main SHA | Original default head reachable |
| Assist PR #1 head | Ahead 340, behind 0, merge-base equals PR head SHA | Original PR head reachable; NOT proof all feature behavior survived later edits |
| Rescue OS main | Ahead 408, behind 0, merge-base equals original main SHA | Original default head reachable |
| Main website main and develop | Compare returned 404 for each | Not verified reachable; reconcile; 404 alone is not proof of missing commits |
| Assist site master | Compare returned 404 | Not verified reachable; reconcile |
| Rescue site main | Compare returned 404 | Not verified reachable; reconcile |

**Priority finding:** project state explicitly says the monorepo main website copy still reflects the former combined site while the externally pinned standalone website is repair-only. The standalone main head includes PR #33 (homepage contact details). Never overwrite the live source with the stale monorepo copy. Assist's open PR should remain open pending independent equivalence review and owner decision, despite its reachable head. Preserve public distribution, signing and existing licensing gates. Assist and Rescue product development has advanced within the monorepo; do not overwrite with standalone defaults.

### 2.2 Branch names captured

**Shiva721254/shivacomputers** (24):  
`claude/project-thread-e2dms1`, `claude/project-thread-subpcr`, `develop`, `feature/boekhouding-isolated-preview`, `feature/bookkeeping-forecast-categories-alerts`, `feature/bookkeeping-sticky-sidebar`, `feature/contact-form-mail-to`, `feature/janaki-restricted-preview-caddy`, `feature/rescue-os-stage-a-safety`, `feature/rescue-os-technician-app`, `feature/sdm-delivery-retry-cancel`, `feature/sdm-github-read-only`, `feature/shiva-assist-release-ready`, `feature/site-launch-prep`, `feature/vps-remove-preview-hosts`, `feature/vps-site-hosting`, `fix/deploy-config-compare-crlf`, `fix/rescue-os-vm-selftest-evidence`, `fix/sdm-docker-build`, `fix/sdm-provider-banner`, `fix/sdm-register-installation-command`, `fix/site-status-failed-first-deploy`, `hotfix/bookkeeping-sticky-sidebar`, `main`.

**ShivaComputers-nl/shivacomputers-web** (18):  
`claude/deploy-release-folders`, `codex/browser-qa-repaired-20261222`, `codex/final-acceptance-qa`, `codex/final-website-remediation-20261222`, `codex/phase1-rehearsal-20261216`, `codex/rehearsal-readiness-r01`, `codex/repair-only-integration`, `codex/sc-web-reconcile-pr24`, `codex/vps-phase1-20261216`, `codex/website-quality-remediation`, `develop`, `docs/strato-vps-migration-2026-12-16`, `docs/update-project-state-vps-reconciliation`, `feature/homepage-hero-contact`, `feature/sc-web-r02-release-preparation`, `feature/sc-web-two-divisions`, `main`, `website/remove-bookkeeping-footer`.

**ShivaComputers-nl/shiva-assist** (2):  
`codex/software-inventory`, `main`.

**ShivaComputers-nl/shiva-assist-site** (2):  
`codex/repair-navigation-compatibility`, `master`.

**ShivaComputers-nl/shiva-rescue-os** (1):  
`main`.

**ShivaComputers-nl/shiva-rescue-site** (2):  
`codex/repair-navigation-compatibility`, `main`.

### 2.3 Evidence limitations

The GitHub CLI could not reach api.github.com from this environment; the connector provided remote metadata and selected ancestry comparisons. No full clones or local object-graph verification, per-branch SHA manifest, immutable backups, tag/annotated-tag/LFS/submodule inventories, workflow/secret metadata export, release asset checksums, issue/review exports, or all active developer worktrees have been obtained. Source tree parity, CI, backup recovery, deployment equivalence and local uncommitted changes are not proven. The absence of an open PR is not evidence that a branch is safe to remove. A Git commit backup is not a backup of GitHub-hosted issue/PR conversations or settings. P00-A is reconnaissance complete; P00-B is HOLD. No claim of final no-loss certification.

## 3. Target module and ownership map

| Existing or planned area | Canonical product responsibility after acceptance | Current source rule |
|---|---|---|
| sites/main-web/ | shivacomputers.nl repair-only website | Standalone remains authoritative for live website until parity/pin switch approved |
| sites/assist-site/ | assist.shivacomputers.nl, release API | Preserve existing internal-technician-only notice and empty public manifest |
| sites/rescue-site/ | rescue.shivacomputers.nl | Reconcile standalone navigation and PHP checks |
| sites/remote-site/ (proposed only) | remote.shivacomputers.nl | Planned only; no implementation or live activation |
| products/shiva-assist/ | Windows technician tool | Monorepo candidate; inspect open PR behavior, preserve consent, verification and signing gates |
| products/rescue-os/ | Rescue OS diagnostics | Preserve monorepo advances, original commits and disk-safety boundaries |
| products/usb-creator/ | Existing USB Creator | Preserve implementation, workflow and physical hardware test gate |
| products/shiva-remote/ (proposed only) | Remote product | Planned only; no implementation approval |
| sites/vps-hosting/ | Existing hosting, deployment pins and rollback | Operational owner gates unchanged; no DNS/server changes |
| infrastructure/ | Existing SDM | Independent review, read-only/default write-off policy preserved |
| engineering/ | Historical standards/evidence | Preserve; canonical standards remain in standalone shiva-engineering |

Keep each module's own dependency lock, CI paths, configuration, versioning, artifacts and acceptance evidence. Shared navigation stays in existing copies for now (independent deploys); consider an explicit shared-source synchronization proposal only after parity is established. Use semantic product-specific release tags without colliding with existing tags. The monorepo is private; never publish the private tree or secrets.

## 4. Preservation protocol — mandatory before any source reconciliation

1. **Freeze coordination:** identify all owners, active agents (Codex/Claude/Antigravity), worktrees, stashes, pending changes, offline patches and unpublished local branches. Obtain owner confirmation of scope and snapshots; no forced resets, checkout changes or deletion in active directories. Do not read or export secrets/customer data into Git.
2. **Exact ref manifest:** obtain fresh full remote SHA inventory for every branch and tag, annotated tag object and peeled target, HEAD/default branch, relevant PR refs, all local unpublished refs and commits. Record repository IDs, visibility, owner and capture time. Refresh just before import only after checking drift.
3. **Independent backups:** obtain complete private, access-controlled mirrors or equivalent full history snapshots of each source and target plus independently stored verified Git bundles; include branch and tag refs without rewriting IDs. Preserve LFS objects, submodule references and associated authorized artifacts if present. Store backups outside active repos. Securely capture GitHub issues, PR numbers, commits, reviews, comments, check evidence, releases/assets and hashes, workflow configuration, protection rules, repository settings and dependency metadata. Never export secret values; record approved provisioning references only.
4. **Restore rehearsal:** restore to isolated disposable clones, validate bundle/object integrity, checkout every recorded branch/tag, compare exact object IDs and file trees, verify binary assets/LFS and independently verify expected count and manifest. Record checksums and two recoverable copies under owner control.
5. **Preserve all origins:** use non-squashing ancestry-preserving Git subtree/merge reconciliation in an isolated migration worktree, preserving original SHA identities and provenance. Retain all branch/tag pointers under collision-safe source-qualified names or verified permanent private archives; keep original source repos intact during reconciliation. Never use history rewriting, force-push, mass rebases, squash-only import, deletion or overwriting refs. Inspect source tree diffs and conflicts manually to preserve current target work. If two branches contain distinct work, retain both for explicit owner/reviewer disposition.
6. **Proof after migration:** compare every original SHA for object reachability via a retained reference (and intended imported heads as ancestors of the target); match source tag objects and branch tip manifest; validate imported file content against approved conflict-resolution records. Recheck source refs for new work. Independent reviewer signs full manifest reconciliation; missing or unexplained data blocks progression. Keep backups after cutover and never delete repos as a routine cleanup.

## 5. Migration sequence and gates

| Phase | Deliverable | Exit gate |
|---|---|---|
| P00-A | This document: remote reconnaissance | Draft prepared; independent review pending |
| P00-B | Exact full refs, PR/release metadata, local inventory, backup and successful test restore | Owner authorizes isolated read-only acquisition and backup work; verify all objects/data and restore independently |
| P01 | Reconcile standalone main website, then Assist site and Rescue site on separate temporary integration tracks | Exact repair-only routes/content/translation parity; latest commits accounted for; no deployment pins changed |
| P02 | Reconcile Assist/Rescue product origins and every unmatched branch; preserve USB Creator | Review Assist PR #1 head and current tree behavior; disposition each branch; no feature regression |
| P03 | Review per-module paths, workspace, shared navigation and pinned SS-STD-001 standard | Preserve existing SC-STD-001 quality/security gates; document conflict between legacy length thresholds and owner global 10-line policy before enforcing; no unrelated mass refactors |
| P04 | Isolated per-module CI verification and artifact rehearsal | Exact-head checks, independent review, reproducible release artifacts; no live changes |
| P05 | Owner approval of canonical ownership and non-production cutover rehearsal | Reference/metadata/backup proofs all pass; route/visual/accessibility tests, release pins and rollback rehearsal pass |
| P06 | Separately approved source-of-truth transition and release | Main and production operations require distinct owner approvals; deploy remains owner-run |
| P07 | Retention and disposition of duplicate sources | Separate owner consent per repository; retain archived history and PR evidence; public release repos may remain active for distribution only |

P01 website reconciliation priority: the repair-only website is highest risk because the live source is currently standalone. Record exact deployed artifact identity without modifying it during authorized read-only operational review. No switch of deployment source without approved equivalent artifact and reversible rollback plan. Do not activate the Janaki preview, change bookkeeping, alter SDM execution/write mode, or retire existing manual verification gates.

CI acceptance includes existing per-module test suites and contracts from docs/VERIFICATION.md, EN/NL parity, PHPUnit/lint and route/accessibility/visual coverage for sites, .NET build/tests and installer checks where applicable, Rescue disk safety and physical USB verification as separate open hardware evidence, and separate SDM tests/review when touched. Verify current root workflow configurations rather than assuming old subfolder copies run. Keep public file distribution gated on existing approval, licensing/signing requirements and current technician-only decision. Preserve all existing manual operational gates. CI success alone never means live release.

## 6. Rollback and change control

Record source and target commit SHA, package/artifact checksums, tested source pins and previous deployed releases before any approved release. Keep originals and private backups available; stop when any new source work, metadata discrepancy, missing object, conflict, failed test, or unexpectedly changed module appears. Before integration, discard only the *isolated candidate* with explicit authorization if needed; never reset active work. After integration, propose a reviewed revert or follow-up PR, not history rewriting. Operational rollback remains separate and follows existing owner-run runbooks and acceptance gates. Do not remove historical pins until rollback rehearsals and retention acceptance.

## 7. Recommended owner decision next

Authorize P00-B only: full read-only remote/local ref and metadata inventory plus isolated, verified private backup and restore rehearsal, no source modification, production action, merges, archive, deletion or release. Provide/confirm a private off-server backup destination with sufficient capacity and controlled access. At completion present an exact manifest, evidence of object recovery, residual losses/limitations, and independent reviewer sign-off. Only then seek P01 separate authorization. Update the private master project register with the approved architecture and reconciliation status after review, without changing unrelated portfolio initiatives.

## 8. Current status

Prepared from six verified GitHub repositories and their documented source/operational state. This is a proposal, not a completed migration. Existing repo objects and branch pointers are untouched by this audit; the only planned remote write is this new document on a dedicated docs branch, for review. No application code, existing branches, source repos, release settings, secrets, DNS, production or deployment were changed. Code tests have not run for this documentation-only proposal. Full independent no-loss proof remains open.
