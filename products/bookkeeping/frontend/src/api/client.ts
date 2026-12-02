// Thin wrapper around fetch: JSON in/out, CSRF header on changes, typed errors.

export interface ApiErrorBody {
  code: string
  message: string
  details: Record<string, string>
}

export class ApiError extends Error {
  constructor(public readonly status: number, public readonly body: ApiErrorBody) {
    super(body.message)
  }
}

let csrfToken = sessionStorage.getItem('csrf') ?? ''

export function setCsrfToken(token: string): void {
  csrfToken = token
  sessionStorage.setItem('csrf', token)
}

// Called when the server says the login is gone (idle timeout, new release, logout elsewhere).
let onSessionExpired: () => void = () => undefined

export function whenSessionExpires(handler: () => void): void {
  onSessionExpired = handler
}

export async function api<T>(method: string, path: string, body?: unknown): Promise<T> {
  const headers: Record<string, string> = { 'Content-Type': 'application/json' }
  if (method !== 'GET' && csrfToken !== '') {
    headers['X-CSRF-Token'] = csrfToken
  }
  const response = await fetch(`/api${path}`, {
    method,
    headers,
    credentials: 'same-origin',
    body: body === undefined ? undefined : JSON.stringify(body),
  })
  const data = await response.json()
  if (response.status === 401 && !path.startsWith('/auth/')) {
    onSessionExpired()
  }
  if (!response.ok) {
    throw new ApiError(response.status, data.error)
  }
  return data as T
}
