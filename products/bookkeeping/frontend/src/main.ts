import { createApp } from 'vue'
import App from './App.vue'
import { router } from './router'
import './styles.css'

import { whenSessionExpires } from './api/client'
import { forgetSession } from './stores/session'

// An expired login always lands on the login page instead of half-working screens.
whenSessionExpires(() => {
  forgetSession()
  void router.push('/login')
})

createApp(App).use(router).mount('#app')
