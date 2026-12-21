import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// React code calls relative /api URLs; the dev server forwards them to the local Functions host (AD-13).
// API_TARGET points a second dev server at another host, e.g. the Robot Framework suite's isolated API.
export default defineConfig({
  plugins: [react()],
  server: {
    proxy: {
      '/api': process.env.API_TARGET ?? 'http://localhost:7071',
    },
  },
})
