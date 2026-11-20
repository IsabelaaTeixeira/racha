import tailwindcss from '@tailwindcss/vite'
import react from '@vitejs/plugin-react'
import { defineConfig } from 'vitest/config'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react(), tailwindcss()],
  server: {
    // Em desenvolvimento, o Vite repassa /api para a API local, como o Caddy faz em produção.
    // changeOrigin: false mantém o Host do navegador (localhost:5173), como o Caddy também
    // mantém: a API monta o endereço de volta do Google com ele e confere a origem dos pedidos
    // (proteção contra CSRF) contra ele. A forma curta ('/api': 'http://...') trocaria o Host.
    proxy: { '/api': { target: 'http://localhost:8000', changeOrigin: false } },
  },
  test: {
    environment: 'jsdom',
    setupFiles: ['./src/test/setup.ts'],
  },
})
