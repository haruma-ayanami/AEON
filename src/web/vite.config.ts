import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'

export default defineConfig({
  plugins: [vue()],
  server: {
    port: 5173,
    strictPort: true,
    proxy: {
      '/api': { target: 'http://127.0.0.1:5180', ws: true },
      '/hubs': { target: 'http://127.0.0.1:5180', ws: true },
      '/health': 'http://127.0.0.1:5180',
    },
  },
})
