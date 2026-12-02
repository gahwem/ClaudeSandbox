import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'

// Dev: Vite serves the UI on :5174 and proxies /api to the .NET backend on :5090.
// Build: output goes into the backend's wwwroot so one process serves everything.
export default defineConfig({
  plugins: [vue()],
  server: {
    host: '127.0.0.1',
    port: 5174,
    proxy: { '/api': 'http://127.0.0.1:5090' },
  },
  build: {
    outDir: '../backend/AnnualReview.Api/wwwroot',
    emptyOutDir: true,
  },
})
