import react from '@vitejs/plugin-react';
import { defineConfig } from 'vite';

// `base: './'` keeps every asset URL relative so the static build works from any
// subpath (GitHub Pages project site, a local folder, or `npm run preview`).
// Routing uses the URL hash so deep links survive the Pages subpath too.
export default defineConfig({
  base: './',
  plugins: [react()],
  build: {
    sourcemap: false,
    target: 'es2022',
  },
});
