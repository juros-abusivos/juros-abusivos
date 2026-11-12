import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// Em dev, /api vai para a API .NET (dotnet run --project backend/src/JuroAbusivo.Api).
export default defineConfig({
  plugins: [react()],
  server: {
    proxy: {
      '/api': 'http://localhost:5080',
    },
  },
})
