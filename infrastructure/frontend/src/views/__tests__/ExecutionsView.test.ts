import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { ref } from 'vue'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { useSession } from '../../stores/session'

const digest = 'a'.repeat(64)
const execution = { id: 'e1', grantId: 'g1', taskId: 't1', operation: 'LocalImplement', bindingKey: 'k', targetRef: 'feature/x', state: 'CandidateReady', requestedAt: '2026-12-02T10:00:00Z', evaluationId: 'v', evaluationReasons: [], finishedAt: '2026-12-02T10:01:00Z', finishReason: null, version: '"1"' }
const candidate = {
  id: 'c1', executionId: 'e1', taskId: 't1', fence: 1, baselineCommit: 'b'.repeat(40), baselineTree: 'c'.repeat(40), patchSha256: 'd'.repeat(64), digest,
  document: JSON.stringify({ files: [{ path: 'src/new.cs', changeKind: 'Create', newMode: '100644', sha256: 'e'.repeat(64) }], checks: [{ command: 'Test', exitCode: 0, timedOut: false }], tests: { total: 3, passed: 3, failed: 0, skipped: 0, failingTests: [] } }),
  patch: 'diff --git a/src/new.cs b/src/new.cs', createdAt: '2026-12-02T10:01:00Z',
}

const integrated = { outcome: 'Integrate', decidedAt: '2026-12-02T10:05:00Z', bundleSha256: 'd'.repeat(64), bundleFileName: 'x.patch', reason: null }
const failedDelivery = { id: 'd1', state: 'Failed', targetRef: 'feature/x', baseRef: 'develop', commitSha: null, pullRequestNumber: null, pullRequestUrl: null, attempts: 5, lastError: 'installation_missing: none', nextAttemptAt: '2026-12-02T11:00:00Z', updatedAt: '2026-12-02T10:30:00Z' }

let reviews: { id: string; verdict: string; candidateDigest: string; createdAt: string; notes: string | null }[] = []
const api = {
  control: vi.fn(async () => ({ isStopped: false, version: '"1"' })),
  stop: vi.fn(async () => ({})),
  executions: vi.fn(async () => ({ items: [execution] })),
  grants: vi.fn(async () => ({ items: [] })),
  tasks: vi.fn(async () => ({ items: [] })),
  execution: vi.fn(async () => execution),
  candidate: vi.fn(async () => candidate),
  reviews: vi.fn(async () => reviews),
  integration: vi.fn(async () => { throw new Error('none') }),
  delivery: vi.fn(async () => { throw new Error('none') }),
  decide: vi.fn(async () => ({ outcome: 'Integrate', decidedAt: '2026-12-02T10:05:00Z', bundleSha256: 'd'.repeat(64), bundleFileName: 'x.patch', reason: null })),
  bundleUrl: () => '/bundle',
  retryDelivery: vi.fn(async () => ({ ...failedDelivery, state: 'Pending', attempts: 0, lastError: null })),
  cancelDelivery: vi.fn(async () => ({ ...failedDelivery, state: 'Cancelled' })),
}

vi.mock('../../governanceApi', async (importOriginal) => {
  const real = await importOriginal<typeof import('../../governanceApi')>()
  return { ...real, gov: () => api, useProjectPicker: () => ({ projects: ref([{ id: 'p1', code: 'SDM' }]), projectId: ref('p1'), loadProjects: async () => {} }) }
})

async function mountAsOwner() {
  const session = useSession()
  session.me = { id: 'u', email: 'o@x', roles: ['Owner'], mfaEnabled: true, mfaSatisfied: true, sessionIssuedAt: '', sessionExpiresAt: '' }
  const { default: View } = await import('../ExecutionsView.vue')
  const wrapper = mount(View)
  await flushPromises()
  await wrapper.find('.link-button').trigger('click')
  await flushPromises()
  return wrapper
}

describe('ExecutionsView (P04-F07)', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    reviews = []
    vi.clearAllMocks()
  })

  it('shows the verified candidate with files, checks and test counts', async () => {
    const w = await mountAsOwner()
    expect(w.text()).toContain(digest)
    expect(w.text()).toContain('src/new.cs')
    expect(w.text()).toContain('3 passed')
  })

  it('does not allow Integrate before an independent Accept', async () => {
    const w = await mountAsOwner()
    expect(w.text()).toContain('needs an independent Accept')
    const integrate = w.findAll('option').find((o) => o.text() === 'Integrate')!
    expect(integrate.attributes('disabled')).toBeDefined()
  })

  it('allows Integrate after an Accept on this digest, only once confirmed', async () => {
    reviews = [{ id: 'r', verdict: 'Accept', candidateDigest: digest, createdAt: '2026-12-02T10:02:00Z', notes: null }]
    const w = await mountAsOwner()
    const integrate = w.findAll('option').find((o) => o.text() === 'Integrate')!
    expect(integrate.attributes('disabled')).toBeUndefined()
    const submit = w.findAll('button').find((b) => b.text() === 'Record decision')!
    expect(submit.attributes('disabled')).toBeDefined()
    await w.find('input[type="checkbox"]').setValue(true)
    await w.findAll('form').at(-1)!.trigger('submit')
    await flushPromises()
    expect(api.decide).toHaveBeenCalledWith(expect.any(String), 'e1', expect.objectContaining({ candidateDigest: digest, outcome: 'Integrate' }))
  })

  it('blocks Integrate when a reviewer requested changes', async () => {
    reviews = [
      { id: 'r1', verdict: 'Accept', candidateDigest: digest, createdAt: '2026-12-02T10:02:00Z', notes: null },
      { id: 'r2', verdict: 'ChangesRequested', candidateDigest: digest, createdAt: '2026-12-02T10:03:00Z', notes: 'Missing tests' },
    ]
    const w = await mountAsOwner()
    expect(w.text()).toContain('requested changes')
    expect(w.findAll('option').find((o) => o.text() === 'Integrate')!.attributes('disabled')).toBeDefined()
  })

  it('shows the emergency stop to the owner and calls stop', async () => {
    const w = await mountAsOwner()
    const stop = w.findAll('button').find((b) => b.text() === 'Emergency stop')!
    await stop.trigger('click')
    await flushPromises()
    expect(api.stop).toHaveBeenCalled()
  })

  it('offers retry and cancel for a failed delivery (owner actions)', async () => {
    api.integration.mockImplementationOnce(async () => integrated as never)
    api.delivery.mockImplementationOnce(async () => failedDelivery as never)
    const w = await mountAsOwner()
    await w.findAll('button').find((b) => b.text() === 'Retry delivery')!.trigger('click')
    await flushPromises()
    expect(api.retryDelivery).toHaveBeenCalledWith(expect.any(String), 'e1')
    expect(w.text()).toContain('Delivery queued again')
    expect(w.findAll('button').some((b) => b.text() === 'Retry delivery')).toBe(false)
  })

  it('requires a reason to cancel a delivery', async () => {
    api.integration.mockImplementationOnce(async () => integrated as never)
    api.delivery.mockImplementationOnce(async () => failedDelivery as never)
    const w = await mountAsOwner()
    const form = w.findAll('form').find((f) => f.text().includes('Cancel delivery'))!
    await form.trigger('submit')
    expect(api.cancelDelivery).not.toHaveBeenCalled()
    await form.find('input').setValue('Wrong branch')
    await form.trigger('submit')
    await flushPromises()
    expect(api.cancelDelivery).toHaveBeenCalledWith(expect.any(String), 'e1', 'Wrong branch')
    expect(w.text()).toContain('Delivery cancelled.')
  })
})
