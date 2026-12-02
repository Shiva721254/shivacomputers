import { reactive } from 'vue'
import { api, setCsrfToken } from '../api/client'
import type { Company } from '../api/types'

// App-wide state: who is logged in and which company is open.
export const session = reactive({
  loggedIn: sessionStorage.getItem('csrf') !== null,
  companies: [] as Company[],
  companyId: Number(sessionStorage.getItem('company') ?? 0),
})

export function completeLogin(csrfToken: string): void {
  setCsrfToken(csrfToken)
  session.loggedIn = true
}

export async function loadCompanies(): Promise<void> {
  const data = await api<{ companies: Company[] }>('GET', '/companies')
  session.companies = data.companies
}

export function selectCompany(id: number): void {
  session.companyId = id
  sessionStorage.setItem('company', String(id))
}

export async function logout(): Promise<void> {
  await api('POST', '/auth/logout').catch(() => undefined)
  forgetSession()
}

/** Clears local login state only (the server session is already gone). */
export function forgetSession(): void {
  sessionStorage.clear()
  session.loggedIn = false
  session.companyId = 0
  session.companies = []
}

export function companyPath(path: string): string {
  return `/companies/${session.companyId}${path}`
}
