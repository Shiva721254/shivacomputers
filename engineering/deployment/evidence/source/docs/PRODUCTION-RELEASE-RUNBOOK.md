# Production release runbook

Status: hosting-independent offline preparation only. No production activation is implemented or authorized by this runbook. Hosting inspection was explicitly deferred by the owner. The existing deployment workflow remains unchanged and still deploys automatically on a main push; do not merge this preparation into main.

## Source binding

The website content under review is frozen R04 commit `55dbdcb1a9cebf05ae709a38547fb32fce178f62`, tree `803de4832f810ed3de952721bb9212b7e344598e`. Develop integration and the independent Linux PHP 8.2, 8.3 and 8.5 matrix passed. This does not establish actual hosting compatibility or deployment readiness.

The smoke contract binds 32 canonical pages and 22 special probes to that baseline. Titles are rebound from the exact R04 translation arrays. Retained route-rendering headings are HTML-decoded and checked against the corresponding R04 translations. Three public asset digests are calculated from exact source bytes. The Python verifier pins the contract SHA-256; modifying the contract requires deliberate regeneration, review and updating that binding.

The contract binds website expectations, not the eventual deployment-tooling commit. Before any release, independently approve the final source commit/tree, build once from its locked dependencies, and bind the resulting immutable artifact manifest and smoke contract externally to the release grant. Never embed a self-referential commit hash.

## Current implementation

`scripts/verify-production-smoke.py` uses only the Python standard library. It validates synthetic captured-response JSON offline. It has no HTTP client, shell execution, upload, hosting access or deployment capability. It is not yet a live production smoke runner.

The supplied contract includes one deferred probe: `F07-X08`, POST to `/en/about` expecting 405. The retained special-probe CSV included this check while the deployment assignment prohibits production POST without separate approval. It is retained as DEFERRED, not silently removed or marked successful. The verifier rejects captures containing this response. A future change must either obtain the distinct POST grant or obtain an approved replacement criterion.

The other 53 checks validate canonical title, language, heading, robots metadata, canonical/hreflang links, navigation presence and security headers; redirect destinations and no-store behavior; error-page indexing; exact robots policy; sitemap URL and alternate-link inventory; asset digests; and status-only private-path results. HTTP-to-HTTPS redirect metadata can be validated offline, but actual TLS certificates, timeouts, server response limits and redirect behavior cannot be proven from synthetic captures.

Private-probe captures must omit response bodies entirely. Reports contain fixed check IDs, dispositions and generic reason codes, not captured bodies, tokens, cookies or header values. This does not certify a capture file itself as sanitized; use only generated fixtures for this phase and never import private production responses.

## Offline usage

Run from the repository root with Python 3.10 or newer:

```text
python scripts/verify-production-smoke.py --report contract-check.json
python scripts/verify-production-smoke.py --responses synthetic-captures.json --report synthetic-report.json
```

Write reports and fixtures outside tracked source paths when possible. No dependencies need installation. Contract-only validation exits 0 and reports CONTRACT_VALID, never production PASS. Synthetic evaluation exits 2/PENDING when all 53 executable checks pass because the POST check and real production verification remain deferred. A malformed input, failed check or output error exits 1. Exit 2 must never be converted into release acceptance.

Capture schema:

```json
{
  "mode": "synthetic",
  "source_commit": "55dbdcb1a9cebf05ae709a38547fb32fce178f62",
  "source_tree": "803de4832f810ed3de952721bb9212b7e344598e",
  "responses": [
    {
      "id": "F07-X14",
      "status": 404,
      "headers": {}
    }
  ]
}
```

The example illustrates one status-only record, not a complete executable capture. A full capture must contain exactly the 53 non-deferred IDs, once each. Non-private records contain `body_b64` for response bytes. Duplicate, missing and unknown IDs fail validation. Bodies are bounded to 1 MiB and the entire input to 64 MiB. XML DTD/entity declarations are rejected. External redirects are not followed or accepted.

## Hosting-dependent work left open

Obtain account-specific evidence for PHP web SAPI/extensions, document-root and private-storage isolation, available disk space, SSH/SFTP restrictions, remote hashing, atomic activation or an independent maintenance barrier, encrypted backup/restore capability, mail configuration and incident ownership. No production checks are authorized by this preparation.

Select one proven mechanism before implementing activation:

- A single atomic active-pointer replacement on one filesystem, with proven webserver/PHP/OPcache behavior.
- A provider document-root switch with demonstrated consistency or an independently persistent barrier.
- Controlled replacement behind an independently verified 503/Retry-After barrier outside all upload targets.

Two sequential directory renames are not atomic. A maintenance page inside a mirrored directory is not a reliable barrier. Without a proven safe option, do not implement or attempt activation. Extra helper paths, host configuration or storage migration require an exact scope amendment.

## Workflow hardening still required

Within the separate approved five-path boundary, replace automatic deployment with workflow_dispatch only. Reject non-main refs and unexpected events before deployment secrets or transfer. Validate the exact 40-hex approved commit and independently verify release-grant and backup references; non-empty strings alone are not effective approval controls.

Keep the reusable Tests workflow protected. It excludes main pushes and contains Composer/PHPUnit steps, not a separate complete lint step. Add necessary lint and platform checks inside the authorized deployment workflow. Do not claim main merges automatically trigger Tests after the deployment push trigger is removed.

The retained production environment evidence shows a main-only branch policy but no required-reviewer rule. Establish a verified reviewer control or an explicitly approved equivalent before activation. Preserve pinned SSH identity, strict host-key checking, deployment serialization and storage exclusion. Reject stale approved releases immediately before switching.

## Artifact, activation and rollback design

Build one immutable artifact from the final approved tree and committed lockfile. Include deployment files and dotfiles in a type/path/mode/SHA-256 manifest. Exclude Git metadata, tests, private storage, credentials and unintended objects. Stage into a unique sibling release directory and validate remote inventory, hashes, permissions and public inaccessibility before activation.

Require separately authorized, encrypted application and consistent private-storage backups plus isolated restore evidence. Preserve stable private storage outside served roots. Do not copy active customer files without an approved consistent-snapshot procedure.

Under a separate activation grant, switch using the proven mechanism, then run the complete authorized smoke contract. Rollback must have prior authorization and restore only the previous application release. Preserve messages and quotas written after backup. Never replace current private storage with a stale snapshot. If activation or rollback is ambiguous, maintain the independent barrier and escalate. Git main reconciliation is a distinct action.

## Required negative verification

Offline verifier tests cover missing/duplicate captures, wrong source binding, modified contract, incorrect language/title/heading, generic HTML with status 200, altered assets, missing security headers, malformed/hostile XML, incorrect sitemap inventory, external redirects, private-body capture and prohibited POST. Passing fixtures demonstrate validator behavior only.

Future isolated deployment rehearsal must cover missing/extra remote files, wrong host key, incomplete backups, interrupted staging, stale/concurrent activation, switch failure, smoke failure, rollback failure, barrier interruption and preservation of synthetic post-backup writes. These checks remain outstanding and must not be marked passed from the offline verifier results.

## Scope and release gates

This phase adds only the smoke verifier, its JSON contract and this runbook. Deployment workflow changes and deployment-safety documentation reconciliation remain deferred. All existing application source, tests.yml, Composer files, private storage and the frozen Antigravity worktree remain unchanged. Keep SDM and sibling repositories separate. Preserve SC-STD-001 and SC-STD-002; no waiver is implied.

Before release: complete hosting proof, resolve the deferred POST criterion, implement/review manual-only workflow hardening and bounded live transport, perform synthetic activation/rollback rehearsal, close final bilingual/privacy and manual Safari/mobile/assistive-technology checks, refresh remote references and obtain distinct main-integration, activation and rollback grants. No current source file or report authorizes those actions.
