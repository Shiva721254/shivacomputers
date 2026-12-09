// Phase 2 governance client. Local planning and approval records only: nothing here executes, dispatches or
// contacts GitHub. Every mutation carries an Idempotency-Key; versioned resources also send If-Match.
import { ref } from 'vue'
import { api, ApiError, request, type Page, type Project } from './api'

export interface MilestoneSummary { id: string; code: string; title: string; state: string; version: string; updatedAt: string }
export interface Milestone { id: string; projectId: string; code: string; title: string; description: string; state: string; version: string; createdAt: string; updatedAt: string }
export interface Criterion { index: number; code: string; text: string }
export interface RequirementSummary { id: string; code: string; milestoneId: string; latestRevision: number; latestRevisionId: string; title: string; createdAt: string }
export interface RequirementRevision { id: string; requirementId: string; requirementCode: string; revision: number; title: string; body: string; acceptanceCriteria: Criterion[]; contentDigest: string; authorId: string; createdAt: string; isLatest: boolean }
export interface TaskSummary { id: string; code: string; title: string; milestoneId: string; taskType: string; state: string; version: string; hasBlocker: boolean; updatedAt: string }
export interface InventoryEntry { path: string; blob: string; mode: string }
export interface Binding { id: string; bindingKey: string; repositoryId: string; installationId: string; accountId: string; provider: string; externalRepositoryId: string; providerMode: string; refName: string; commitSha: string; treeSha: string; observedAt: string; inventoryCount: number; inventoryDigest: string; inventory: InventoryEntry[] | null }
export interface Task { id: string; projectId: string; milestoneId: string; code: string; title: string; objective: string; taskType: string; state: string; blocker: string | null; completionReference: string | null; completedBy: string | null; completedAt: string | null; version: string; dependencyIds: string[]; requirementRevisionIds: string[]; repositoryBindings: Binding[] | null; createdAt: string; updatedAt: string }
export interface Progress { projectId: string; milestones: Record<string, number>; tasks: Record<string, number>; pendingProposals: number | null; activeGrantCount: number; staleGrantCount: number | null; openRisks: number; projectStopped: boolean; globalStopped: boolean; executionAcceptance: string; asOf: string; providerMode: string; redacted: boolean }
export interface ProposalSummary { id: string; code: string; proposalDigest: string; state: string; taskCount: number; submittedBy: string; submittedAt: string; expiresAt: string; grantId: string | null }
export interface Decision { id: string; proposalId: string; proposalDigest: string; decision: string; decidedBy: string; decidedAt: string; reason: string; operationId: string }
export interface ProposalDetail { id: string; projectId: string; code: string; schemaVersion: number; proposalDigest: string; canonicalDocument: string; state: string; tasks: { taskId: string; version: string }[]; submittedBy: string; submittedAt: string; expiresAt: string; decision: Decision | null; grantId: string | null; driftWarnings: string[]; limitations: string[] }
export interface ScopeEntry { bindingKey: string; path: string; changeKind: string; expectedBlob: string | null; expectedMode: string | null; allowedMode: string | null }
export interface Gate { code: string; operation: string; kind: string; description: string; status: string }
export interface OperationPlan { operation: string; bindingKey: string | null; targetRef: string | null; gateCodes: string[] }
export interface GrantSummary { id: string; proposalId: string; proposalCode: string; status: string; statusReasons: string[]; approvedAt: string; expiresAt: string }
export interface GrantDetail { id: string; projectId: string; proposalId: string; proposalCode: string; proposalDigest: string; canonicalDocument: string; grantDigest: string; decisionId: string; approvedBy: string; approvedAt: string; expiresAt: string; globalEpoch: string; projectEpoch: string; status: string; statusReasons: string[]; operations: string[]; operationPlans: OperationPlan[]; scope: ScopeEntry[]; gates: Gate[]; revocation: { kind: string; revokedBy: string | null; revokedAt: string; reason: string } | null; executionAllowed: false; providerMode: string }
export interface Evaluation { evaluationId: string; grantId: string; proposalDigest: string; decision: string; reasonCodes: string[]; diagnostics: { code: string; bindingKey: string | null; path: string | null }[]; evaluatedAt: string; providerMode: string; inventoryAssurance: string; executionAllowed: false }
export interface PolicyProfile { allowedOperations: string[]; allowedRefPrefixes: string[]; protectedPaths: string[]; maxGrantHours: number; maxScopeEntries: number; requireIndependentReview: boolean }
export interface PolicyRevision { id: string; code: string; revision: number; profile: PolicyProfile; profileDigest: string; createdBy: string; createdAt: string }
export interface PolicyAssignment { id: string; scopeKey: string; repositoryId: string | null; sequence: string; policyId: string; policyCode: string; policyRevision: number; active: boolean; assignedBy: string; assignedAt: string }
export interface Control { scopeKey: string; isStopped: boolean; epoch: string; version: string; reason: string; changedAt: string | null; globalIsStopped: boolean }
export interface ArchitectureDecision { id: string; code: string; revision: number; title: string; context: string; decision: string; consequences: string; supersedesId: string | null; authorId: string; createdAt: string; isLatest: boolean }
export interface Risk { id: string; code: string; taskId: string | null; title: string; description: string; likelihood: number; impact: number; score: number; treatment: string; ownerId: string; dueAt: string | null; state: string; dispositionReason: string | null; version: string; createdAt: string; updatedAt: string }
export interface EvidenceReference { label: string; reference: string; digest: string | null }
export interface HandoffSummary { id: string; taskId: string | null; grantId: string | null; snapshotDigest: string; authorId: string; createdAt: string }
export interface Handoff { id: string; projectId: string; taskId: string | null; grantId: string | null; summary: string; nextAction: string; evidenceReferences: EvidenceReference[]; evidenceVerified: false; snapshotDigest: string; authorId: string; createdAt: string; provenance: string }

/** Export envelope (schema 2). `approved` is immutable approved content; `current` is live context, never approved. */
export interface ExportProvenance { approvedContentSource: string; currentContextSource: string; inventoryAssurance: string; digestScope: string }
export interface AssignmentExport { banner: string; status: string; schemaVersion: number; digestAlgorithm: string; provenance: ExportProvenance; approved: Record<string, unknown>; current: Record<string, unknown> & { label: string }; exportedAt: string; executionAllowed: false; exportDigest: string }
export interface HandoffExport { banner: string; schemaVersion: number; digestAlgorithm: string; projectId: string; projectCode: string; provenance: ExportProvenance; handoff: Record<string, unknown>; current: Record<string, unknown> & { label: string }; exportedAt: string; executionAllowed: false; exportDigest: string }

// Phase 3 contained execution (F01–F07). Executions run only the scripted agent in an isolated workspace; the result is
// a reviewed patch bundle the owner downloads. SDM never pushes, opens PRs or merges.
export interface Execution { id: string; grantId: string; taskId: string; operation: string; bindingKey: string; targetRef: string; state: string; requestedAt: string; evaluationId: string; evaluationReasons: string[]; finishedAt: string | null; finishReason: string | null; version: string }
export interface Candidate { id: string; executionId: string; taskId: string; fence: number; baselineCommit: string; baselineTree: string; patchSha256: string; digest: string; document: string; patch: string; createdAt: string }
export interface CandidateFile { path: string; changeKind: string; oldBlob: string | null; newBlob: string | null; oldMode: string | null; newMode: string | null; sha256: string | null }
export interface CandidateCheck { command: string; exitCode: number; timedOut: boolean }
export interface Review { id: string; candidateId: string; executionId: string; candidateDigest: string; reviewerId: string; verdict: string; notes: string | null; createdAt: string }
export interface Delivery { id: string; state: string; targetRef: string; baseRef: string; commitSha: string | null; pullRequestNumber: number | null; pullRequestUrl: string | null; attempts: number; lastError: string | null; nextAttemptAt: string; updatedAt: string }
export interface PreparedPatch { id: string; taskId: string; sha256: string; bytes: number; uploadedBy: string; uploadedAt: string }
export interface Integration { id: string; candidateId: string; executionId: string; candidateDigest: string; outcome: string; decidedBy: string; reason: string | null; bundleSha256: string; bundleFileName: string; decidedAt: string }

/** Files and checks from the candidate's canonical document (the digest covers exactly this document). */
export interface CandidateTests { total: number; passed: number; failed: number; skipped: number; failingTests: string[] }
export function candidateContents(c: Candidate): { files: CandidateFile[]; checks: CandidateCheck[]; tests: CandidateTests | null } {
  const doc = JSON.parse(c.document) as { files?: CandidateFile[]; checks?: CandidateCheck[]; tests?: CandidateTests | null }
  return { files: doc.files ?? [], checks: doc.checks ?? [], tests: doc.tests ?? null }
}

export const PLANNING_BANNER = 'PLANNING EXPORT — NOT AN EXECUTION AUTHORIZATION'
export const STALE_BANNER = 'STALE/HISTORICAL — DO NOT EXECUTE'

/** A user action keeps one key across retries, so an uncertain (503) result can be retried without duplicating it. */
export class Action {
  key = newKey()

  renew(): void {
    this.key = newKey()
  }
}

export function newKey(): string {
  return crypto.randomUUID()
}

const q = (params: Record<string, string | undefined>): string => {
  const s = Object.entries(params).filter(([, v]) => v).map(([k, v]) => `${k}=${encodeURIComponent(v!)}`).join('&')
  return s ? `?${s}` : ''
}

const tag = (version: string): Record<string, string> => ({ 'If-Match': `"${version}"` })

function mutate<T>(method: string, path: string, body: unknown, key: string, version?: string): Promise<T> {
  return request<T>(method, path, body, { 'Idempotency-Key': key, ...(version ? tag(version) : {}) })
}

export function gov(projectId: string) {
  const P = `/projects/${projectId}`
  return {
    milestones: (cursor?: string) => request<Page<MilestoneSummary>>('GET', `${P}/milestones${q({ cursor })}`),
    milestone: (id: string) => request<Milestone>('GET', `${P}/milestones/${id}`),
    createMilestone: (key: string, body: { code: string; title: string; description: string }) => mutate<Milestone>('POST', `${P}/milestones`, body, key),
    updateMilestone: (key: string, id: string, version: string, body: { title?: string; description?: string; state?: string }) => mutate<Milestone>('PATCH', `${P}/milestones/${id}`, body, key, version),
    requirements: (milestoneId: string) => request<Page<RequirementSummary>>('GET', `${P}/milestones/${milestoneId}/requirements`),
    createRequirement: (key: string, milestoneId: string, body: { code: string; title: string; body: string; acceptanceCriteria: { code: string; text: string }[] }) =>
      mutate<RequirementRevision>('POST', `${P}/milestones/${milestoneId}/requirements`, body, key),
    revisions: (requirementId: string) => request<Page<RequirementRevision>>('GET', `${P}/requirements/${requirementId}/revisions`),
    revise: (key: string, requirementId: string, body: { expectedLatestRevision: number; title: string; body: string; acceptanceCriteria: { code: string; text: string }[] }) =>
      mutate<RequirementRevision>('POST', `${P}/requirements/${requirementId}/revisions`, body, key),
    tasks: (filter: { milestoneId?: string; state?: string; cursor?: string } = {}) => request<Page<TaskSummary>>('GET', `${P}/tasks${q(filter)}`),
    task: (id: string) => request<Task>('GET', `${P}/tasks/${id}`),
    createTask: (key: string, body: { milestoneId: string; code: string; title: string; objective: string; taskType: string }) => mutate<Task>('POST', `${P}/tasks`, body, key),
    updateTask: (key: string, id: string, version: string, body: { title?: string; objective?: string; state?: string; blocker?: string; completionReference?: string }) =>
      mutate<Task>('PATCH', `${P}/tasks/${id}`, body, key, version),
    addDependency: (key: string, id: string, version: string, prerequisiteId: string) => mutate<Task>('POST', `${P}/tasks/${id}/dependencies`, { prerequisiteId }, key, version),
    removeDependency: (key: string, id: string, version: string, prerequisiteId: string) => mutate<Task>('POST', `${P}/tasks/${id}/dependencies/remove`, { prerequisiteId }, key, version),
    linkRequirements: (key: string, id: string, version: string, requirementRevisionIds: string[]) => mutate<Task>('POST', `${P}/tasks/${id}/requirements`, { requirementRevisionIds }, key, version),
    bindRepositories: (key: string, id: string, version: string, bindings: { repositoryId: string; installationId: string; baselineRef: string; commitSha: string; treeSha: string; inventory: InventoryEntry[] }[]) =>
      mutate<Task>('POST', `${P}/tasks/${id}/repository-bindings`, { bindings }, key, version),
    progress: () => request<Progress>('GET', `${P}/progress`),
    proposals: () => request<Page<ProposalSummary>>('GET', `${P}/proposals`),
    proposal: (id: string) => request<ProposalDetail>('GET', `${P}/proposals/${id}`),
    submit: (key: string, body: { code: string; taskIds: string[]; durationHours: number; scope: { bindingKey: string; path: string; changeKind: string; allowedMode: string | null }[]; operationPlans: OperationPlan[]; extraGates: { code: string; operation: string; description: string }[] }) =>
      mutate<ProposalDetail>('POST', `${P}/proposals`, body, key),
    approve: (key: string, id: string, proposalDigest: string) => mutate<GrantDetail>('POST', `${P}/proposals/${id}/approve`, { proposalDigest, acknowledged: true }, key),
    reject: (key: string, id: string, proposalDigest: string, reason: string) => mutate<Decision>('POST', `${P}/proposals/${id}/reject`, { proposalDigest, reason }, key),
    withdraw: (key: string, id: string, proposalDigest: string, reason: string) => mutate<Decision>('POST', `${P}/proposals/${id}/withdraw`, { proposalDigest, reason }, key),
    grants: () => request<Page<GrantSummary>>('GET', `${P}/grants`),
    grant: (id: string) => request<GrantDetail>('GET', `${P}/grants/${id}`),
    revoke: (key: string, id: string, reason: string) => mutate<GrantDetail>('POST', `${P}/grants/${id}/revoke`, { reason }, key),
    evaluate: (id: string, body: { taskId: string; operation: string; bindingKey?: string | null; targetRef?: string | null; candidateCommitSha?: string | null; candidateTreeSha?: string | null; candidateInventory?: InventoryEntry[] | null }) =>
      request<Evaluation>('POST', `${P}/grants/${id}/evaluate`, body),
    assignment: (id: string) => request<AssignmentExport>('GET', `${P}/grants/${id}/assignment`),
    policies: () => request<Page<PolicyRevision>>('GET', `${P}/policies`),
    createPolicy: (key: string, body: { code: string; expectedLatestRevision: number; profile: PolicyProfile }) => mutate<PolicyRevision>('POST', `${P}/policies`, body, key),
    assignments: () => request<Page<PolicyAssignment>>('GET', `${P}/policy-assignments`),
    assign: (key: string, body: { repositoryId: string | null; policyId: string; expectedSequence: number }) => mutate<PolicyAssignment>('POST', `${P}/policy-assignments`, body, key),
    control: () => request<Control>('GET', `${P}/governance-control`),
    stop: (key: string, version: string, reason: string) => mutate<Control>('POST', `${P}/governance-control/stop`, { reason }, key, version),
    resume: (key: string, version: string, reason: string) => mutate<Control>('POST', `${P}/governance-control/resume`, { reason, acknowledged: true }, key, version),
    decisions: () => request<Page<ArchitectureDecision>>('GET', `${P}/decisions`),
    createDecision: (key: string, body: { code: string; title: string; context: string; decision: string; consequences: string; supersedesId: string | null }) =>
      mutate<ArchitectureDecision>('POST', `${P}/decisions`, body, key),
    risks: (state?: string) => request<Page<Risk>>('GET', `${P}/risks${q({ state })}`),
    createRisk: (key: string, body: { code: string; taskId: string | null; title: string; description: string; likelihood: number; impact: number; treatment: string; ownerId: string; dueAt: string | null }) =>
      mutate<Risk>('POST', `${P}/risks`, body, key),
    updateRisk: (key: string, id: string, version: string, body: Partial<{ title: string; description: string; likelihood: number; impact: number; treatment: string; state: string; dispositionReason: string }>) =>
      mutate<Risk>('PATCH', `${P}/risks/${id}`, body, key, version),
    handoffs: () => request<Page<HandoffSummary>>('GET', `${P}/handoffs`),
    handoff: (id: string) => request<Handoff>('GET', `${P}/handoffs/${id}`),
    createHandoff: (key: string, body: { taskId: string | null; grantId: string | null; summary: string; nextAction: string; evidenceReferences: EvidenceReference[] }) =>
      mutate<Handoff>('POST', `${P}/handoffs`, body, key),
    exportHandoff: (id: string) => request<HandoffExport>('GET', `${P}/handoffs/${id}/export`),
    executions: (cursor?: string) => request<Page<Execution>>('GET', `${P}/executions${q({ cursor })}`),
    execution: (id: string) => request<Execution>('GET', `${P}/executions/${id}`),
    requestExecution: (key: string, grantId: string, body: { taskId: string; operation: string; bindingKey: string; targetRef: string }) =>
      mutate<Execution>('POST', `${P}/grants/${grantId}/executions`, body, key),
    cancelExecution: (key: string, id: string, reason: string) => mutate<Execution>('POST', `${P}/executions/${id}/cancel`, { reason }, key),
    candidate: (id: string) => request<Candidate>('GET', `${P}/executions/${id}/candidate`),
    reviews: (id: string) => request<Review[]>('GET', `${P}/executions/${id}/candidate/reviews`),
    review: (key: string, id: string, body: { candidateDigest: string; verdict: string; notes: string | null }) =>
      mutate<Review>('POST', `${P}/executions/${id}/candidate/reviews`, body, key),
    integration: (id: string) => request<Integration>('GET', `${P}/executions/${id}/candidate/integration`),
    decide: (key: string, id: string, body: { candidateDigest: string; outcome: string; reason: string | null }) =>
      mutate<Integration>('POST', `${P}/executions/${id}/candidate/integration`, body, key),
    preparedPatch: (taskId: string) => request<PreparedPatch>('GET', `${P}/tasks/${taskId}/prepared-patch`),
    uploadPatch: (key: string, taskId: string, patch: string) => mutate<PreparedPatch>('POST', `${P}/tasks/${taskId}/prepared-patch`, { patch }, key),
    delivery: (id: string) => request<Delivery>('GET', `${P}/executions/${id}/candidate/delivery`),
    retryDelivery: (key: string, id: string) => mutate<Delivery>('POST', `${P}/executions/${id}/candidate/delivery/retry`, {}, key),
    cancelDelivery: (key: string, id: string, reason: string) => mutate<Delivery>('POST', `${P}/executions/${id}/candidate/delivery/cancel`, { reason }, key),
    bundleUrl: (id: string) => `/api/v1${P}/executions/${id}/candidate/bundle`,
  }
}

export const globalControl = {
  get: () => request<Control>('GET', '/governance-control'),
  stop: (key: string, version: string, reason: string) => mutate<Control>('POST', '/governance-control/stop', { reason }, key, version),
  resume: (key: string, version: string, reason: string) => mutate<Control>('POST', '/governance-control/resume', { reason, acknowledged: true }, key, version),
}

/** Plain-language handling for stale, forbidden and uncertain results. Never retries automatically. */
export function governanceMessage(error: unknown): { text: string; reload: boolean; uncertain: boolean } {
  if (!(error instanceof ApiError)) return { text: 'The request failed. Check your connection, then reload before trying again.', reload: true, uncertain: true }
  const p = error.problem
  const ref = p.correlationId ? ` (reference ${p.correlationId})` : ''
  switch (p.status) {
    case 401: return { text: `Your session ended. Sign in again${ref}.`, reload: false, uncertain: false }
    case 403: return { text: p.code === 'reauthentication_required' ? `Sign out and sign in again with MFA (within 10 minutes) to continue${ref}.` : `${p.detail ?? 'Not allowed.'}${ref}`, reload: false, uncertain: false }
    case 409: if (p.code === 'integrity_mismatch') return { text: `The stored record failed its integrity check; do not use it and report it${ref}.`, reload: false, uncertain: false }
      if (p.code === 'snapshot_incomplete') return { text: `${p.detail ?? 'The approved snapshot is incomplete.'}${ref}`, reload: false, uncertain: false }
      return { text: `${p.detail ?? 'This changed or conflicts with current state.'} Reload and review before deciding again${ref}.`, reload: true, uncertain: false }
    case 422: if (p.code === 'export_too_large') return { text: `${p.detail ?? 'The export exceeds 1 MiB.'} Nothing was exported${ref}.`, reload: false, uncertain: false }
      return { text: `${p.detail ?? error.message}${ref}`, reload: false, uncertain: false }
    case 412: return { text: `Someone else changed this. Reload to see the current version${ref}.`, reload: true, uncertain: false }
    case 428: return { text: `This change needs the current version. Reload and try again${ref}.`, reload: true, uncertain: false }
    case 503: return { text: `The outcome is uncertain. Reload to see the current state; retrying the same action reuses its key and cannot duplicate it${ref}.`, reload: true, uncertain: true }
    default: return { text: `${p.detail ?? error.message}${ref}`, reload: false, uncertain: false }
  }
}

/**
 * Markdown wrapper around the exact JSON document (canonically equivalent JSON; values are not altered, so exportDigest recomputes over the parsed document).
 * Pretty-printed JSON never puts a raw newline inside a string, so no line of it can close the fence; the fence is
 * still made longer than any backtick run in the text for defence in depth.
 */
export function toMarkdown(value: unknown, banner: string = PLANNING_BANNER): string {
  const json = JSON.stringify(value, null, 2)
  const longest = Math.max(2, ...(json.match(/`+/g) ?? []).map((m) => m.length))
  const fence = '`'.repeat(longest + 1)
  return `> ${banner}\n\n${fence}json\n${json}\n${fence}\n`
}

// Shared, in-memory project selection for the governance views (never stored in browser storage).
const projectList = ref<Project[]>([])
const selectedProjectId = ref('')

export function useProjectPicker() {
  async function loadProjects(): Promise<void> {
    projectList.value = (await api.projects()).items
    if (!projectList.value.some((p) => p.id === selectedProjectId.value)) selectedProjectId.value = projectList.value[0]?.id ?? ''
  }

  return { projects: projectList, projectId: selectedProjectId, loadProjects }
}

/** "CODE: text" per line → acceptance criteria. */
export function parseCriteria(text: string): { code: string; text: string }[] {
  return text.split('\n').map((l) => l.trim()).filter(Boolean).map((l) => {
    const i = l.indexOf(':')
    return i > 0 ? { code: l.slice(0, i).trim(), text: l.slice(i + 1).trim() } : { code: '', text: l }
  })
}

/** "mode blob path" per line → declared inventory. */
export function parseInventory(text: string): InventoryEntry[] {
  return text.split('\n').map((l) => l.trim()).filter(Boolean).map((l) => {
    const [mode = '', blob = '', ...rest] = l.split(/\s+/)
    return { mode, blob, path: rest.join(' ') }
  })
}
