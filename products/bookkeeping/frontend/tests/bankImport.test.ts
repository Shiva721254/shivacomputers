import { describe, expect, it } from 'vitest'
import { ApiError } from '../src/api/client'
import { addResult, describeImportError, emptyResult } from '../src/bankImport'

const apiError = (status: number, file?: string) =>
  new ApiError(status, { code: 'validation_failed', message: 'The input is not valid.', details: file ? { file } : {} })

describe('bank import feedback', () => {
  it('adds up the results of several files', () => {
    const total = addResult(addResult(emptyResult(), { imported: 3, duplicates: 1, matched: 1 }), { imported: 2, duplicates: 0, matched: 0 })
    expect(total).toEqual({ imported: 5, duplicates: 1, matched: 1 })
  })

  it('explains each kind of failure in plain words', () => {
    expect(describeImportError('a.xml', apiError(422, 'invalid_camt'))).toBe('a.xml: This is not a CAMT.053 bank statement (XML). If your bank gave you a ZIP file, unzip it first and choose the .xml files inside.')
    expect(describeImportError('b.xml', apiError(422, 'camt_without_entries'))).toContain('no bank statement lines')
    expect(describeImportError('c.xml', apiError(413))).toContain('too large')
    expect(describeImportError('d.xml', new Error('boom'))).toBe('d.xml: Something went wrong. Nothing was saved.')
  })
})
