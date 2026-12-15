import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// Aspire inyecta la URL de la API como variable de entorno al referenciarla desde el AppHost.
const apiUrl =
  process.env.services__api__https__0 ??
  process.env.services__api__http__0 ??
  'http://localhost:5190'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  server: {
    port: process.env.PORT ? Number(process.env.PORT) : 5173,
    proxy: {
      // En desarrollo, las llamadas a /api van a la API de ASP.NET Core (misma origen → sin CORS).
      '/api': { target: apiUrl, changeOrigin: true, secure: false },
    },
  },
})
