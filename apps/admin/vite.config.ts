import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

// Built files are served by the API at /admin/. In `npm run dev` the API calls go to
// localhost:3000 through the proxy, so no CORS setup is needed.
export default defineConfig({
  base: '/admin/',
  plugins: [react()],
  server: { port: 5173, host: true, proxy: { '/v1': 'http://localhost:3000' } },
  build: { outDir: 'dist', emptyOutDir: true },
});
