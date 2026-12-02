import { createApp } from 'vue'
import { createRouter, createWebHistory } from 'vue-router'
import App from './App.vue'
import { setUnauthorizedHandler } from './api'
import { loadSession, session } from './store'
import './styles.css'

const router = createRouter({
  history: createWebHistory(),
  routes: [
    { path: '/login', name: 'login', component: () => import('./views/LoginView.vue'), meta: { bare: true, public: true } },
    { path: '/no-access', name: 'no-access', component: () => import('./views/NoAccessView.vue'), meta: { bare: true, public: true } },
    { path: '/', name: 'home', component: () => import('./views/HomeView.vue') },
    { path: '/team', name: 'team', component: () => import('./views/TeamView.vue') },
    { path: '/reviews/:id(\\d+)/:side(self|manager)', name: 'form', component: () => import('./views/EvaluationView.vue') },
    { path: '/reviews/:id(\\d+)/meeting', name: 'meeting', component: () => import('./views/MeetingView.vue') },
    { path: '/hr/:campaignId(\\d+)?', name: 'hr', component: () => import('./views/HrView.vue') },
    { path: '/:rest(.*)', redirect: '/' },
  ],
  scrollBehavior: () => ({ top: 0 }),
})

/** Where to send someone who is not (or no longer) logged in, depending on the authentication mode. */
function goToLogin(returnTo: string) {
  if (session.authMode === 'Oidc') {
    window.location.href = `/api/auth/login?returnUrl=${encodeURIComponent(returnTo)}`
    return false
  }
  if (session.authMode === 'Dev') return { name: 'login', query: { redirect: returnTo } }
  // Windows: the browser negotiates automatically; reaching here means the account was not recognised.
  return { name: 'no-access' }
}

router.beforeEach(async (to) => {
  if (!session.loaded) await loadSession()
  if (to.meta.public) return true
  if (session.me) return true
  if (session.accessError) return { name: 'no-access' }
  return goToLogin(to.fullPath)
})

setUnauthorizedHandler(() => {
  session.me = null
  const target = goToLogin(router.currentRoute.value.fullPath)
  if (target) router.push(target)
})

createApp(App).use(router).mount('#app')
