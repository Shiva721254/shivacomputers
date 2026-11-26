import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'

// Production build is served same-origin by the ASP.NET Core API (src/Shiva.DevOps.Api/wwwroot, untracked output).
export default defineConfig({
  plugins: [vue()],
  build: {
    outDir: '../src/Shiva.DevOps.Api/wwwroot',
    emptyOutDir: true,
    sourcemap: false,
    cssCodeSplit: false,
    modulePreload: { polyfill: false },
  },
  server: {
    // Local development only: forward API calls to a locally running API.
    proxy: { '/api': { target: 'http://127.0.0.1:5080', changeOrigin: false } },
  },
})
