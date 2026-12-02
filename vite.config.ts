import react from '@vitejs/plugin-react';
import { defineConfig } from 'vite';

// `base: './'` keeps every asset URL relative so the static build works from any
// subpath (GitHub Pages project site, a local folder, or `npm run preview`).
// Routing uses the URL hash so deep links survive the Pages subpath too.
//
// Vite's dev/preview servers reject requests whose Host header is not localhost
// (DNS-rebinding protection). A hosted live-preview proxy forwards such hosts,
// so allow any host ONLY when explicitly requested:
//   FH_BINGO_DEV_ALLOW_ANY_HOST=1 npm run dev -- --host 0.0.0.0
// Plain `npm run dev` keeps the default strict behaviour.
const allowAnyHost = process.env.FH_BINGO_DEV_ALLOW_ANY_HOST === '1';
const hostSettings: { allowedHosts?: true } = allowAnyHost ? { allowedHosts: true } : {};

export default defineConfig({
  base: './',
  plugins: [react()],
  server: hostSettings,
  preview: hostSettings,
  build: {
    sourcemap: false,
    target: 'es2022',
  },
});
