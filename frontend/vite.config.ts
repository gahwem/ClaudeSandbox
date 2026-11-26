import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'

// Dev: Vite serves the UI on :5173 and proxies /api to the local .NET backend.
// Build: output goes into the backend's wwwroot so one process serves everything.
export default defineConfig({
  plugins: [vue()],
  server: {
    host: '127.0.0.1',
    port: 5173,
    proxy: { '/api': 'http://127.0.0.1:5080' },
  },
  build: {
    outDir: '../backend/PracticeMate.Api/wwwroot',
    emptyOutDir: true,
  },
})
