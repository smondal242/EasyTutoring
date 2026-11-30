import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'
import tailwindcss from '@tailwindcss/vite'
import { VitePWA } from 'vite-plugin-pwa'

// Dev: the SPA runs on :5173 and proxies /api to the .NET API on :5080, so browser and API share one origin
// (cookies just work, no CORS). Production: the same-origin setup is the API container serving these files.
const apiTarget = process.env.API_URL ?? 'http://127.0.0.1:5080' // not "localhost": on macOS it can resolve to ::1 first while Kestrel listens on IPv4

export default defineConfig({
  plugins: [
    react(),
    tailwindcss(),
    VitePWA({
      registerType: 'autoUpdate',
      manifest: {
        name: 'EasyTutoring',
        short_name: 'EasyTutoring',
        description: 'Classes, bookings and progress for your tutoring centre',
        theme_color: '#4f46e5',
        background_color: '#ffffff',
        display: 'standalone',
        start_url: '/',
        icons: [{ src: 'icon.svg', sizes: 'any', type: 'image/svg+xml', purpose: 'any' }],
      },
      workbox: {
        // Never cache API calls or the sign-in redirect; only the app shell.
        navigateFallbackDenylist: [/^\/api\//],
        runtimeCaching: [],
      },
    }),
  ],
  server: {
    host: true, // listen on LAN so you can open it on your phone: http://<laptop-ip>:5173
    port: 5173,
    proxy: { '/api': { target: apiTarget, changeOrigin: false } },
  },
})
