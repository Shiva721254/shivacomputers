// Typed, same-origin REST client. Cookies are HttpOnly; the anti-forgery token is kept in memory only.

export interface Problem {
  status: number
  title?: string
  detail?: string
  code?: string
  correlationId?: string
  retryable?: boolean
}

export class ApiError extends Error {
  constructor(public readonly problem: Problem) {
    super(problem.detail ?? problem.title ?? `Request failed (${problem.status})`)
  }
}

export interface Page<T> { items: T[]; nextCursor: string | null }
export interface Me { id: string; email: string; roles: string[]; mfaEnabled: boolean; mfaSatisfied: boolean; sessionIssuedAt: string; sessionExpiresAt: string }
export interface Project { id: string; code: string; name: string; status: string; version: number; createdAt: string; updatedAt: string; repositoryCount: number }
export interface Observation { observedAt: string; isStale: boolean; providerMode: string }
export interface Repository { id: string; provider: string; externalId: string; name: string; visibility: string; defaultBranch: string; accessState: string; observation: Observation; projectCodes: string[] }
export interface RefObs { name: string; commitSha: string; treeSha: string | null; observedAt: string }
export interface PullRequest { number: number; title: string; state: string; headSha: string; baseRef: string; observedAt: string }
export interface Pipeline { externalRunId: string; attempt: number; name: string; headSha: string; status: string; conclusion: string; observedAt: string }
export interface SyncRun { id: string; startedAt: string; finishedAt: string | null; disposition: string | null; completeInventory: boolean; errorCode: string | null }
export interface SyncJob { id: string; installationId: string; state: string; attempts: number; nextAttemptAt: string; lastErrorCode: string | null; createdAt: string; updatedAt: string; lastRun: SyncRun | null }
export interface Installation { id: string; accountLogin: string; installationId: string; providerMode: string; status: string; repositoryCount: number; lastJob: SyncJob | null }
export interface SyncAccepted { jobId: string; state: string; providerMode: string; statusUrl: string }
export interface AuditEvent { id: string; actor: string; operationId: string; eventType: string; projectId: string | null; repositoryId: string | null; outcome: string; correlationId: string; detail: string | null; createdAt: string }
export interface Health { status: string; database: string; providerMode: string; checkedAt: string; version: string }
export interface SystemStatus {
  status: 'Healthy' | 'Degraded' | 'Unavailable'
  database: string
  worker: 'Running' | 'Stale' | 'NotSeen'
  workerSeenAt: string | null
  workerVersion: string | null
  pendingOutbox: number
  failedOutbox: number
  lastSyncFinishedAt: string | null
  lastSyncDisposition: string | null
  backup: { state: 'NotConfigured' | 'None' | 'Recent' | 'Old'; latestAt: string | null; latestBytes: number | null; count: number }
  disk: { freeBytes: number; totalBytes: number; freePercent: number; state: 'Ok' | 'Low' } | null
  providerMode: string
  version: string
  checkedAt: string
}

let csrfToken: string | null = null

async function csrf(): Promise<string> {
  if (csrfToken) return csrfToken
  const response = await fetch('/api/v1/auth/csrf', { credentials: 'same-origin' })
  const body = (await response.json()) as { token: string }
  csrfToken = body.token
  return csrfToken
}

/** The token is bound to the signed-in identity; refresh it after sign-in or sign-out. */
export function resetCsrf(): void {
  csrfToken = null
}

export async function request<T>(method: string, path: string, body?: unknown, headers: Record<string, string> = {}): Promise<T> {
  const init: RequestInit = { method, credentials: 'same-origin', headers: { Accept: 'application/json', ...headers } }
  if (method !== 'GET') {
    ;(init.headers as Record<string, string>)['X-XSRF-TOKEN'] = await csrf()
  }
  if (body !== undefined) {
    ;(init.headers as Record<string, string>)['Content-Type'] = 'application/json'
    init.body = JSON.stringify(body)
  }
  let response = await fetch(`/api/v1${path}`, init)
  if (response.status === 403 && method !== 'GET') {
    const problem = (await response.clone().json().catch(() => ({}))) as Problem
    if (problem.code === 'csrf_invalid') {
      resetCsrf()
      ;(init.headers as Record<string, string>)['X-XSRF-TOKEN'] = await csrf()
      response = await fetch(`/api/v1${path}`, init)
    }
  }
  if (response.status === 204) return undefined as T
  const text = await response.text()
  const data = text ? (JSON.parse(text) as unknown) : undefined
  if (!response.ok) {
    throw new ApiError({ status: response.status, ...(data as Partial<Problem>) })
  }
  return data as T
}

export const api = {
  me: () => request<Me>('GET', '/me'),
  login: (email: string, password: string) => request<{ status: string }>('POST', '/auth/login', { email, password }),
  loginMfa: (code: string) => request<{ status: string }>('POST', '/auth/login/mfa', { code }),
  loginRecovery: (code: string) => request<{ status: string }>('POST', '/auth/login/recovery', { code }),
  logout: () => request<void>('POST', '/auth/logout'),
  revokeSessions: () => request<void>('POST', '/auth/sessions/revoke'),
  mfaSetup: () => request<{ sharedKey: string; authenticatorUri: string }>('POST', '/auth/mfa/setup'),
  mfaEnable: (code: string) => request<{ recoveryCodes: string[] }>('POST', '/auth/mfa/enable', { code }),
  projects: (cursor?: string) => request<Page<Project>>('GET', `/projects${cursor ? `?cursor=${encodeURIComponent(cursor)}` : ''}`),
  createProject: (code: string, name: string) => request<Project>('POST', '/projects', { code, name }),
  updateProject: (id: string, version: number, patch: { name?: string; status?: string }) =>
    request<Project>('PATCH', `/projects/${id}`, patch, { 'If-Match': `"${version}"` }),
  associate: (projectId: string, repositoryId: string) => request<void>('POST', `/projects/${projectId}/repositories`, { repositoryId }),
  dissociate: (projectId: string, repositoryId: string) => request<void>('DELETE', `/projects/${projectId}/repositories/${repositoryId}`),
  repositories: (cursor?: string) => request<Page<Repository>>('GET', `/repositories${cursor ? `?cursor=${encodeURIComponent(cursor)}` : ''}`),
  refs: (id: string) => request<RefObs[]>('GET', `/repositories/${id}/refs`),
  pullRequests: (id: string) => request<PullRequest[]>('GET', `/repositories/${id}/pull-requests`),
  pipelines: (id: string) => request<Pipeline[]>('GET', `/repositories/${id}/pipelines`),
  installations: () => request<Installation[]>('GET', '/installations'),
  sync: (installationId: string, key: string) => request<SyncAccepted>('POST', `/installations/${installationId}/sync`, undefined, { 'Idempotency-Key': key }),
  job: (id: string) => request<SyncJob>('GET', `/sync-jobs/${id}`),
  audit: (cursor?: string) => request<Page<AuditEvent>>('GET', `/audit${cursor ? `?cursor=${encodeURIComponent(cursor)}` : ''}`),
  health: () => request<Health>('GET', '/system/health'),
  systemStatus: () => request<SystemStatus>('GET', '/system/status'),
}

export function formatTime(value: string | null | undefined): string {
  if (!value) return '—'
  return new Date(value).toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short' })
}

export function shortSha(sha: string): string {
  return sha.slice(0, 8)
}

export function errorMessage(error: unknown): string {
  if (error instanceof ApiError) {
    const id = error.problem.correlationId ? ` (reference ${error.problem.correlationId})` : ''
    return `${error.message}${id}`
  }
  return 'The request failed. Check your connection and try again.'
}
