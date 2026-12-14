import { describe, expect, it } from 'vitest'
import { providerBanner } from './providerBanner'

describe('provider banner', () => {
  it('says read-only GitHub when the server observes real GitHub', () => {
    const banner = providerBanner('GitHub')
    expect(banner.title).toBe('Read-only GitHub')
    expect(banner.text).toContain('No repository writes')
    expect(banner.text).not.toContain('No live GitHub connection')
  })

  it('stays synthetic by default, before sign-in and for unknown modes', () => {
    for (const mode of ['Synthetic', null, 'Other']) {
      expect(providerBanner(mode).title).toBe('Synthetic data')
    }
  })
})
