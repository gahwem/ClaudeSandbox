import { createApp } from 'vue'
import { createRouter, createWebHistory } from 'vue-router'
import App from './App.vue'
import './styles.css'

const router = createRouter({
  history: createWebHistory(),
  routes: [
    { path: '/', name: 'dashboard', component: () => import('./views/DashboardView.vue') },
    { path: '/inbox/:id?', name: 'inbox', component: () => import('./views/InboxView.vue') },
    { path: '/tasks', name: 'tasks', component: () => import('./views/TasksView.vue') },
    { path: '/letters/:id?', name: 'letters', component: () => import('./views/LettersView.vue') },
    { path: '/assistant', name: 'assistant', component: () => import('./views/AssistantView.vue') },
    { path: '/patients/:id?', name: 'patients', component: () => import('./views/PatientsView.vue') },
    { path: '/privacy', name: 'privacy', component: () => import('./views/PrivacyView.vue') },
    { path: '/settings', name: 'settings', component: () => import('./views/SettingsView.vue') },
    { path: '/:rest(.*)', redirect: '/' },
  ],
})

createApp(App).use(router).mount('#app')
