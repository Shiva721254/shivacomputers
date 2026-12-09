import { createRouter, createWebHistory } from 'vue-router'
import { session } from './stores/session'

export const router = createRouter({
  history: createWebHistory(),
  routes: [
    { path: '/login', component: () => import('./views/LoginView.vue'), meta: { public: true } },
    { path: '/companies', component: () => import('./views/CompaniesView.vue') },
    { path: '/', component: () => import('./views/DashboardView.vue'), meta: { company: true } },
    { path: '/invoices', component: () => import('./views/InvoicesView.vue'), meta: { company: true } },
    { path: '/invoices/:id', component: () => import('./views/InvoiceView.vue'), meta: { company: true } },
    { path: '/purchases', component: () => import('./views/PurchasesView.vue'), meta: { company: true } },
    { path: '/bank/forecast', component: () => import('./views/ForecastView.vue'), meta: { company: true } },
    { path: '/bank/insights', component: () => import('./views/SpendingView.vue'), meta: { company: true } },
    { path: '/bank', component: () => import('./views/BankView.vue'), meta: { company: true } },
    { path: '/contacts', component: () => import('./views/ContactsView.vue'), meta: { company: true } },
    { path: '/reports', component: () => import('./views/ReportsView.vue'), meta: { company: true } },
    { path: '/hours', component: () => import('./views/HoursView.vue'), meta: { company: true } },
    { path: '/settings', component: () => import('./views/SettingsView.vue'), meta: { company: true } },
    { path: '/opening-balance', component: () => import('./views/OpeningBalanceView.vue'), meta: { company: true } },
    { path: '/vat', component: () => import('./views/VatView.vue'), meta: { company: true } },
  ],
})

router.beforeEach((to) => {
  if (!to.meta.public && !session.loggedIn) {
    return '/login'
  }
  if (to.meta.company && session.companyId === 0) {
    return '/companies'
  }
  return true
})
