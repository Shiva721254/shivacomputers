import { afterEach, describe, expect, it, vi } from 'vitest'
import { api, whenSessionExpires } from '../src/api/client'

function respond(status: number, body: unknown): void {
  vi.stubGlobal('fetch', vi.fn(async () => new Response(JSON.stringify(body), { status })))
}

describe('api client', () => {
  afterEach(() => vi.unstubAllGlobals())

  it('reports an expired session on 401 outside the login endpoints', async () => {
    const expired = vi.fn()
    whenSessionExpires(expired)
    respond(401, { error: { code: 'not_logged_in', message: 'Please log in.', details: {} } })
    await expect(api('GET', '/companies')).rejects.toThrow('Please log in.')
    expect(expired).toHaveBeenCalledOnce()
  })

  it('does not treat a wrong password as an expired session', async () => {
    const expired = vi.fn()
    whenSessionExpires(expired)
    respond(401, { error: { code: 'invalid_credentials', message: 'Wrong.', details: {} } })
    await expect(api('POST', '/auth/login', {})).rejects.toThrow('Wrong.')
    expect(expired).not.toHaveBeenCalled()
  })

  it('turns a non-JSON error page into an ApiError with the status code', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response('<html>Too large</html>', { status: 413, statusText: 'Payload Too Large' })))
    await expect(api('POST', '/companies/1/bank/import', {})).rejects.toMatchObject({ status: 413, body: { code: 'http_413' } })
  })
})
