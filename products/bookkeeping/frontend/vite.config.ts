import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'

// The built app lands in backend/public so one STRATO folder serves both API and app.
export default defineConfig({
  plugins: [vue()],
  build: {
    outDir: '../backend/public',
    emptyOutDir: false,
    rollupOptions: { input: 'app.html' },
  },
  server: {
    proxy: { '/api': process.env.VITE_API_TARGET ?? 'http://localhost:8080' },
  },
  test: { environment: 'jsdom' },
})
