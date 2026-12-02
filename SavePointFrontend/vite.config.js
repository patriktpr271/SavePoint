import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'
import tailwindcss from '@tailwindcss/vite'

// Where the dev server forwards /api calls. Defaults to `dotnet run` (5044);
// set API_PROXY_TARGET=http://localhost:8080 to use the Docker Compose backend.
const apiTarget = process.env.API_PROXY_TARGET || 'http://localhost:5044'

export default defineConfig({
  base: '/', // Ensures assets are loaded from root when served from wwwroot
  build: {
    outDir: 'dist',
    assetsDir: 'assets',
    sourcemap: false, // Disable sourcemaps for production
    rollupOptions: {
      output: {
        manualChunks: undefined,
      },
    },
  },
  server: {
    proxy: {
      '/api': {
        target: apiTarget,
        changeOrigin: true,
        secure: false,
      },
      '/hangfire': {
        target: apiTarget,
        changeOrigin: true,
        secure: false,
        ws: true,
      }
    }
  },
  plugins: [react(), tailwindcss()],
})
