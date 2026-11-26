# Phase 2 scope — SDM-P02 rev 1.0 (Project Governance, Approval Management and Policy Enforcement)

Normative sources: `SDM-P02-SPEC-001` rev 1.0, `SCOPE.json` and `SCOPE.md` of the SDM-P02 planning package. Baseline: R02 commit `88e531e36b5a48d925d9a0aa65a216aa7740733c`, tree `0bd2b1673064358ac9949a25cc507e8dc7596341`.

## In scope
- Local planning records: milestones, requirements with immutable revisions, development tasks (Planning/Execution), task dependencies, requirement links and declared repository baselines (synthetic provider mode only).
- Programme proposals (≤ 20 tasks) captured as one canonical, digested, immutable document; human Owner (MFA, recent session) approval of the exact digest; reject and withdraw.
- Immutable grants with scope/operation/gate projections, derived status (Active, Expired, Revoked, Invalidated), owner revocation and recorded material-drift invalidation.
- Deterministic policy evaluation **previews** (`executionAllowed` is always `false`), policy revisions and assignments (intersection with hard built-in limits), project and global emergency stop with epochs.
- Architecture decisions (revision chain), risks, handoff checkpoints, and planning exports (assignment and handoff).
- 22 additive PostgreSQL tables (38 application tables in total) through one additive migration `GovernanceFoundation`, append-only triggers and runtime-role ACLs.
- Vue views: Milestones, Tasks, Approvals, Governance, Knowledge.

## Out of scope (unchanged prohibitions)
- Any execution: no agent dispatch, queue, shell, Git or provider write, publish, merge or deployment. FeaturePublish and DevelopIntegrate exist only as previewable names that are never permitted.
- Live GitHub, real GitHub App credentials, paid AI usage, home-server or production operations, other business repositories.
- Phase 3 (agent lifecycle, verified candidates, independent review ingestion, CI binding).
- Publication, branch push or merge of this candidate before independent acceptance.

## Path boundary
136 tracked files: 85 protected baseline files unchanged, 21 modify-only files, 28 named new files and two generated migration files (`20261126160226_GovernanceFoundation.cs` and `.Designer.cs`). No new packages, workflows, scripts, deletions, renames or mode changes.
