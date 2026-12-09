<script setup lang="ts">
import { computed } from 'vue'
import { useRouter } from 'vue-router'
import { t, toggleLanguage } from './i18n'
import { logout, session } from './stores/session'

const router = useRouter()
const showNav = computed(() => session.loggedIn && session.companyId > 0)
const companyName = computed(() => session.companies.find((c) => c.id === session.companyId)?.name ?? '')
const links = [
  { to: '/', key: 'dashboard' }, { to: '/invoices', key: 'invoices' }, { to: '/purchases', key: 'purchases' },
  { to: '/bank', key: 'bankNav' }, { to: '/bank/insights', key: 'spendingNav' }, { to: '/bank/forecast', key: 'forecastNav' }, { to: '/contacts', key: 'contacts' }, { to: '/vat', key: 'vat' }, { to: '/hours', key: 'hours' }, { to: '/reports', key: 'reports' }, { to: '/opening-balance', key: 'openingBalance' }, { to: '/settings', key: 'settings' },
] as const

async function signOut(): Promise<void> {
  await logout()
  await router.push('/login')
}
</script>

<template>
  <div class="shell" :class="{ 'shell--nav': showNav }">
    <aside v-if="showNav" class="nav">
      <div class="nav__brand">Shiva <span>{{ t('appName') }}</span></div>
      <RouterLink to="/companies" class="nav__company">{{ companyName || t('chooseCompany') }}</RouterLink>
      <RouterLink v-for="link in links" :key="link.to" :to="link.to" class="nav__link">{{ t(link.key) }}</RouterLink>
      <div class="nav__bottom">
        <button class="link" @click="toggleLanguage">{{ t('language') }}</button>
        <button class="link" @click="signOut">{{ t('logout') }}</button>
      </div>
    </aside>
    <main class="main"><RouterView /></main>
  </div>
</template>
