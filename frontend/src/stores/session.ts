import { defineStore } from 'pinia'
import { computed, ref } from 'vue'
import { api, ApiError, resetCsrf, type Me } from '../api'

export const useSession = defineStore('session', () => {
  const me = ref<Me | null>(null)
  const loaded = ref(false)

  const isOwner = computed(() => me.value?.roles.includes('Owner') ?? false)
  /** Owner operations need MFA in this session. */
  const canAdminister = computed(() => isOwner.value && (me.value?.mfaSatisfied ?? false))
  const needsMfaEnrollment = computed(() => isOwner.value && !(me.value?.mfaEnabled ?? false))

  async function refresh(): Promise<void> {
    try {
      me.value = await api.me()
    } catch (error) {
      if (error instanceof ApiError && error.problem.status === 401) me.value = null
      else throw error
    } finally {
      loaded.value = true
    }
  }

  async function signOut(): Promise<void> {
    try {
      await api.logout()
    } finally {
      me.value = null
      resetCsrf()
    }
  }

  function clear(): void {
    me.value = null
    resetCsrf()
  }

  return { me, loaded, isOwner, canAdminister, needsMfaEnrollment, refresh, signOut, clear }
})
