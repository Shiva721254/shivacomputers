import { describe, expect, it } from 'vitest'
import { candidateContents, type Candidate } from './governanceApi'

describe('candidateContents', () => {
  it('reads files, checks and tests from the canonical document', () => {
    const c = { document: JSON.stringify({ files: [{ path: 'a' }], checks: [{ command: 'Test', exitCode: 1, timedOut: false }], tests: null }) } as Candidate
    const r = candidateContents(c)
    expect(r.files).toHaveLength(1)
    expect(r.checks[0]?.exitCode).toBe(1)
    expect(r.tests).toBeNull()
  })

  it('treats a schema-1 document without tests as no tests', () => {
    expect(candidateContents({ document: '{"files":[],"checks":[]}' } as Candidate).tests).toBeNull()
  })
})
