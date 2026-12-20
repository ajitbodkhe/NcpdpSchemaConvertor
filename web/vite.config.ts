import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// React code calls relative /api URLs; the dev server forwards them to the local Functions host (AD-13).
export default defineConfig({
  plugins: [react()],
  server: {
    proxy: {
      '/api': 'http://localhost:7071',
    },
  },
})
