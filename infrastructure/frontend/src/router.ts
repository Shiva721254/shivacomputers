import { createRouter, createWebHistory } from 'vue-router'
import { useSession } from './stores/session'

export const router = createRouter({
  history: createWebHistory(),
  routes: [
    { path: '/', name: 'dashboard', component: () => import('./views/DashboardView.vue'), meta: { title: 'Overview' } },
    { path: '/projects', name: 'projects', component: () => import('./views/ProjectsView.vue'), meta: { title: 'Projects' } },
    { path: '/repositories', name: 'repositories', component: () => import('./views/RepositoriesView.vue'), meta: { title: 'Repositories' } },
    { path: '/synchronization', name: 'synchronization', component: () => import('./views/SynchronizationView.vue'), meta: { title: 'Synchronization' } },
    { path: '/milestones', name: 'milestones', component: () => import('./views/MilestonesView.vue'), meta: { title: 'Milestones' } },
    { path: '/tasks', name: 'tasks', component: () => import('./views/TasksView.vue'), meta: { title: 'Tasks' } },
    { path: '/approvals', name: 'approvals', component: () => import('./views/ApprovalsView.vue'), meta: { title: 'Approvals' } },
    { path: '/executions', name: 'executions', component: () => import('./views/ExecutionsView.vue'), meta: { title: 'Executions' } },
    { path: '/governance', name: 'governance', component: () => import('./views/GovernanceView.vue'), meta: { title: 'Governance' } },
    { path: '/knowledge', name: 'knowledge', component: () => import('./views/KnowledgeView.vue'), meta: { title: 'Knowledge' } },
    { path: '/system', name: 'system', component: () => import('./views/SystemView.vue'), meta: { title: 'System' } },
    { path: '/audit', name: 'audit', component: () => import('./views/AuditView.vue'), meta: { title: 'Audit' } },
    { path: '/account', name: 'account', component: () => import('./views/AccountView.vue'), meta: { title: 'Account' } },
    { path: '/sign-in', name: 'sign-in', component: () => import('./views/SignInView.vue'), meta: { title: 'Sign in', public: true } },
    { path: '/:pathMatch(.*)*', redirect: '/' },
  ],
})

router.beforeEach(async (to) => {
  const session = useSession()
  if (!session.loaded) await session.refresh()
  if (to.meta.public) return session.me ? { name: 'dashboard' } : true
  if (!session.me) return { name: 'sign-in', query: { next: to.fullPath } }
  if (session.needsMfaEnrollment && to.name !== 'account') return { name: 'account' }
  return true
})

router.afterEach((to) => {
  document.title = `${String(to.meta.title ?? 'Overview')} · Shiva DevOps Manager`
})
