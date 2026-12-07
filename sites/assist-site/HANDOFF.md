# Handoff: shiva-assist-site (SAS)

> **Monorepo note (7 Dec 2026):** this file comes from before this project moved into the
> `Shiva721254/shivacomputers` monorepo. Start with the root [AGENTS.md](../../AGENTS.md). Its branch, PR and
> authority rules replace any repository name, branch name, "do not commit/push/run tests" restriction or
> acceptance step below. The engineering rules and architecture notes below still apply.

**Checkpoint:** 29 November 2026 · **Agent:** Claude · **Programme:** SC-MASTER-002, lane SAS

## Baseline

| Item | Value |
|---|---|
| Repository | `ShivaComputers-nl/shiva-assist-site`, branch `master` |
| Baseline commit | `8e51a7633796202eb6f484f3e1a57ad6523eb51f` |
| Baseline tree | `3e8e9daa7d60fef6255ea1ee4aa0c4292dbbf93e` (69 blobs, matches `SCOPE.json`) |
| Authority | Owner authorization of 28 November 2026 (source-only, exact SAS paths), extended by the owner on 29 November 2026 to a branch, a pull request and the CI run that the push triggers. No merge, deployment or settings change. |

## Why CI failed (run 45365387223)

The workflow file was invalid YAML. In the last step, `php -r '... flags: JSON_THROW_ON_ERROR);'` was a plain scalar containing `: `, which YAML reads as a mapping separator. GitHub could not parse the file, so the run had no jobs. No test had failed. The step now uses a block scalar.

## Changes in this candidate (11 of 12 scope paths)

| Path | Change |
|---|---|
| `.github/workflows/ci.yml` | YAML fix; PHP 8.5 added to the matrix; `composer validate`; `fail-fast: false`, timeout and concurrency; still read-only permissions |
| `src/Releases/Release.php` | Split validation into small methods (SC-STD-001). New rules: real calendar dates, no credentials in the download URL, unique string architectures, notes keyed by two-letter codes with non-empty text. `API_SCHEMA` and `ARCHITECTURES` constants |
| `src/Releases/JsonReleaseRepository.php` | Split into small methods; rejects duplicate versions and non-list `releases`; public `all()` for integrity checks |
| `src/Controllers/ApiController.php` | Uses `Release::API_SCHEMA` (same output) |
| `tests/ReleaseTest.php` | 7 more invalid-field cases; contract key order of the API representation |
| `tests/ApiTest.php` | Asserts channel, size and notes of the API body |
| `tests/ReleaseManifestIntegrityTest.php` | New: shipped manifest schema, validity for configured hosts, EN/NL notes, duplicate versions, malformed manifests |
| `docs/RELEASE-DISTRIBUTION.md` | New: the three release contracts and the pre-publication gates |
| `AGENTS.md`, `HANDOFF.md` | New: agent instructions and this handoff |
| `README.md` | Updated validation, test and CI descriptions; link to the distribution doc |

## Held: `composer.lock`

It is in `SCOPE.json` `create`, but `.gitignore` line 2 ignores `/composer.lock`, and `.gitignore` is not in scope. A real lockfile also needs dependency resolution, which the authorization prohibits. The owner must decide whether to (a) drop it from scope, or (b) add `.gitignore` to scope and supply a lockfile from a separately authorized resolution.

## Not verified (prohibited in this grant)

- Lint and PHPUnit were not run locally. The first execution is the CI run on branch `claude/sas-release-contracts`. Behaviour change: an existing manifest with duplicate versions, impossible dates, credential URLs, duplicate architectures or non-code note keys is now rejected. The shipped `data/releases.json` is empty and is unaffected.
- Candidate branch: `claude/sas-release-contracts`, based on `master` `8e51a76`.

## Next actions

1. Owner decision on `composer.lock`.
2. Check the PR's CI result on PHP 8.2–8.5, then owner review. Merging needs separate approval.
3. Independent acceptance against the 18 SAS criteria (not available to this agent; map each criterion to evidence).
