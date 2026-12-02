# Architecture — SDM Phase 1

## Layers
| Project | Depends on | Responsibility |
|---|---|---|
| Domain | — | Entities, invariants, value rules (Project, Repository, RepositoryRef, SyncJob, AuditEvent, observations) |
| Application | Domain | Use cases (ProjectCatalogService, RepositorySyncService), ports (IGitHubObserver, IProjectStore, ISyncJobStore, IAuditStore), authorization policies |
| Infrastructure | Application, Domain | EF Core + Npgsql, stores, SyntheticGitHubObserver, GitHubObserver (unregistered), Identity stores, outbox dispatcher, migrations |
| Api | all | Composition root: REST API, Identity endpoints, CLI (`migrate`, `seed-synthetic`, `provision-user`), SPA hosting |
| Worker | Application, Infrastructure | Composition root: durable synchronization worker |

ArchitectureTests enforce these references (P01-T06).

## Data (schema `sdm`, snake_case)
Application tables: projects, repositories, repository_refs, project_repositories, project_memberships, github_accounts, github_installations, installation_repositories, sync_jobs, sync_runs, sync_inventory_entries, outbox_messages, pull_request_observations, pipeline_observations, audit_events, system_settings.
Identity tables: identity_users, identity_roles, identity_user_roles, identity_user_claims, identity_user_logins, identity_user_tokens, identity_role_claims.

Key constraints: repositories unique by provider external ID (stable identity across renames); unique project codes; restrictive FKs; check constraints on states and SHA formats; partial unique index `ux_sync_jobs_one_running` (one running job per installation); audit append-only trigger.

## API (`/api/v1`)
- Auth: `GET auth/csrf`, `POST auth/login`, `auth/login/mfa`, `auth/login/recovery`, `auth/logout`, `auth/sessions/revoke`, `GET auth/mfa/setup`, `POST auth/mfa/enable`
- `GET me`, `GET system/health`
- Projects: `GET/POST projects`, `GET/PATCH projects/{id}` (ETag/If-Match), `POST projects/{id}/repositories`, `DELETE projects/{id}/repositories/{repositoryId}`
- Repositories: `GET repositories`, `GET repositories/{id}`, `.../refs`, `.../pull-requests`, `.../pipelines`
- Synchronization: `GET installations`, `POST installations/{id}/sync` (Idempotency-Key, 202), `GET sync-jobs/{id}`
- `GET audit`
Errors use RFC 9457 problem details with a correlation ID. Lists are cursor-paged (max 100).

## Synchronization
1. Request → `sync_jobs` row + outbox message in one transaction (idempotent per key).
2. Worker claims under an advisory lock with `FOR UPDATE SKIP LOCKED`; lease 60 s, heartbeat 15 s, `fencing_version` incremented per claim.
3. Observer builds a plan; `ApplyAsync` re-reads the job `FOR UPDATE` and rejects expired or stale-fence leases.
4. Outcomes: complete inventory → missing repos `AccessLost`; incomplete → nothing removed; permission error → Blocked/Restricted, data Stale; outage → Retrying, data Stale; invalid schema → Failed.
5. Retry: 5·2^(n-1) s with jitter, honours Retry-After, capped at 15 min, max 3 attempts.

## Frontend
Vue 3 SPA: Overview, Projects, Repositories, Synchronization, Milestones, Tasks, Approvals, Governance, Knowledge, Audit, Account, Sign-in. A persistent "Synthetic data" banner is shown on every screen. CSRF token is held in memory only.

## Governance (Phase 2)
- **Domain** (`GovernancePlanning`, `GovernanceAuthority`, `GovernancePolicy`, `GovernanceKnowledge`): entities with private setters and UUIDv7 keys double as EF entities; invariants (transitions, limits, paths, digests) live here. `Canonical` implements SDM-CANON-1.
- **Application**: `GovernancePlanningService`, `GovernanceApprovalService`, `GovernanceExportService` and the side-effect-free `GovernancePolicyEvaluator`. They depend only on `IGovernanceStore`/`IGovernanceSession` (no EF types). `GovKernel` centralizes access resolution, audit, If-Match, idempotency, quotas and typed cursors. Results carry an exact HTTP status (`GovResult<T>`).
- **Infrastructure**: `GovernanceStore` runs writes in one SERIALIZABLE transaction (previews: READ COMMITTED), takes ordered locks (control → project → proposal/grant advisory → tasks), retries 40001/40P01/23505 before commit (≤ 4 attempts), maps domain errors (422/409/412) and reports an unknown commit as 503. Failure audits are written after rollback in a separate transaction. `GovernanceEntityConfigurations` maps the 22 tables; migration `GovernanceFoundation` adds triggers, revokes and the global control row.
- **API**: three controllers derive from `GovernanceControllerBase`, which reads the bounded raw body, builds the mutation envelope (route key, Idempotency-Key, request digest, If-Match) and the caller from claims. Program.cs, IdentityEndpoints and Contracts are unchanged; governance results map through `ProblemDetailsConfiguration.ToGovernanceResult`.
- **Evaluation flow**: verify grant digest and projections → standing checks (controls/epochs, project, tasks, milestones, requirements, dependency graph, policy, catalog identity and association, baseline freshness/drift) → request checks (task, exact operation plan, protected targets, prerequisites, declared candidate scope diff, independent gates) → decision. Material drift is recorded once and is irreversible.

## Execution lifecycle (Phase 3, in progress)
- **F01 execution requests** (`ExecutionRequest`, `GovernanceExecutionService`, migration `ExecutionFoundation`, table `execution_requests`): `POST projects/{p}/grants/{g}/executions` re-runs the complete policy evaluation of the exact operation (shared `EvaluateGrantAsync`, also used by previews) inside one serializable transaction with locks in store order (control → project → grant → tasks). Only `LocalImplement`/`LocalVerify` with an allowed decision, an Owner MFA session and a recent session (≤ 10 min) are admitted. One active execution per task (service check + partial unique index). Emergency stop (project or global) and grant revocation cancel active executions in the same transaction. The runtime role cannot delete execution history. Admission runs nothing; the runner arrives with F02.
- **F02 runner** (`ExecutionRunner` in the worker, `IExecutionRunStore`/`ExecutionRunStore`, migration `ExecutionRunner`): claims the oldest admitted (or lease-expired) execution with `FOR UPDATE SKIP LOCKED`; every claim increments `fencing_version`. A heartbeat renews the lease and re-checks emergency stops, epochs, revocation and grant expiry; when it fails the agent's token is cancelled and nothing is recorded. Only the current fence holder with a live lease can complete (CandidateReady/Failed). A check constraint ties `Running` to a lease. The default `NoExecutionAgent` always fails safely until F04 registers the scripted agent.
- **F03 isolated workspace** (`IWorkspaceFactory`/`IExecutionWorkspace`, `Infrastructure/Workspaces`): the claim now carries the declared baseline (repository, commit, tree from the task binding). The workspace clones the local mirror `{MirrorRoot}/{repositoryId:N}.git` into a fresh directory, checks out the declared commit detached, verifies the declared tree (`baseline_mismatch` otherwise), removes `origin`, and is deleted on dispose (also after a failed preparation). Only the four allowlisted commands (restore, build, test, format) can run; each gets a scrubbed environment (no inherited variables or secrets; private HOME and NuGet cache), below-normal priority, a hard timeout that kills the process tree, capped output and a disk limit. Cancellation (stop, revocation, lost lease) kills the running command. Network egress is restricted at the host: the worker container may reach only the package registries; the workspace itself never contacts a remote.
- **F04 scripted agent** (`ScriptedExecutionAgent`, config `Agent:Mode` = `None` (default) | `Scripted`; any other value stops startup): deterministic, no AI, no network. For `LocalImplement` it reads the operator-prepared patch `{Agent:ScriptRoot}/{taskId:N}.patch` (≤ 1 MB, data only), applies it all-or-nothing with `git apply --check` first, then runs restore → build → test in the isolated workspace. `LocalVerify` runs the checks on the unchanged baseline. Any missing/rejected patch, refused workspace or failing command ends the execution as Failed with a short summary. The workspace is deleted afterwards; F05 will capture the verified candidate before that.
- **F05 verified candidate** (`ExecutionCandidate`, `CandidateScope`, migration `ExecutionCandidates`, table `execution_candidates`): after the checks pass, the agent captures every change in the workspace (`git add --all`, binary-safe full-index patch and raw records written to a file, SHA-256 of each new file) before the workspace is deleted. On completion the store re-reads the grant scope from the database (the worker is not trusted) and accepts the result only when every changed file matches a rule exactly: path, change kind, expected old blob and mode, allowed new mode; no symlinks, no mode-only changes, no empty change set. LocalVerify must leave the workspace unchanged. The accepted candidate stores the patch (≤ 1 MB), its SHA-256, a canonical SDM-CANON-2 document (baseline, files, checks, fence) and its digest; reviews and the owner decision bind to that digest. The runtime role can only insert and read candidates. `GET projects/{p}/executions/{e}/candidate` returns it.
- **F06 independent review** (`CandidateReview`, migration `CandidateReviews`, table `candidate_reviews`): `POST projects/{p}/executions/{e}/candidate/reviews` with `{candidateDigest, verdict: Accept | ChangesRequested, notes}`. Requires detailed access (Auditor, or Owner); the person who started the execution can never review it (`reviewer_not_independent`) and the runner is a system actor without an account. The verdict must name the exact candidate digest (`digest_mismatch`), ChangesRequested needs notes, and each reviewer gives at most one verdict per candidate. Reviews are audited and immutable (runtime role: insert and read only). A solo owner therefore needs a second account with the Auditor role to review.
