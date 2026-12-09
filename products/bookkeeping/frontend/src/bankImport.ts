// Bank statement import: adds up the results of several files and explains failures in plain words.
import { ApiError } from './api/client'
import { t } from './i18n'

export interface ImportResult { imported: number; duplicates: number; matched: number }

export function emptyResult(): ImportResult {
  return { imported: 0, duplicates: 0, matched: 0 }
}

export function addResult(total: ImportResult, next: ImportResult): ImportResult {
  return { imported: total.imported + next.imported, duplicates: total.duplicates + next.duplicates, matched: total.matched + next.matched }
}

/** One sentence for the owner, e.g. "december.xml: this file holds no bank statement lines." */
export function describeImportError(fileName: string, error: unknown): string {
  return `${fileName}: ${reason(error)}`
}

function reason(error: unknown): string {
  if (!(error instanceof ApiError)) {
    return t('errorGeneric')
  }
  if (error.status === 413) {
    return t('camtTooLarge')
  }
  const code = error.body.details?.file
  if (code === 'invalid_camt') {
    return t('camtInvalid')
  }
  return code === 'camt_without_entries' ? t('camtEmpty') : error.body.message
}
