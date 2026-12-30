import react from '@vitejs/plugin-react';
import { defineConfig } from 'vite';
export default defineConfig({ plugins: [react()], base: './', build: { target: 'edge120', chunkSizeWarningLimit: 1500 } });
