import { ref } from 'vue'
import { ApiError } from '../api/client'
import { t } from '../i18n'

/** Runs a server action and exposes busy state, a general error and per-field errors. */
export function useAction() {
  const busy = ref(false)
  const error = ref('')
  const fieldErrors = ref<Record<string, string>>({})

  async function run<T>(action: () => Promise<T>): Promise<T | undefined> {
    busy.value = true
    error.value = ''
    fieldErrors.value = {}
    try {
      return await action()
    } catch (e) {
      showError(e)
      return undefined
    } finally {
      busy.value = false
    }
  }

  function showError(e: unknown): void {
    if (e instanceof ApiError) {
      error.value = e.body.message
      fieldErrors.value = e.body.details ?? {}
      return
    }
    error.value = t('errorGeneric')
  }

  return { busy, error, fieldErrors, run }
}
