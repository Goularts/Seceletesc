/// <reference types="vitest/config" />
import { fileURLToPath } from 'node:url';
import type { ClientRequest } from 'node:http';
import { defineConfig, type ProxyOptions } from 'vite';
import react from '@vitejs/plugin-react';

// Servidor do laboratório (mesma origem em produção do laboratório; aqui, via proxy, sem CORS).
const API = 'https://127.0.0.1:7443';
const raiz = fileURLToPath(new URL('.', import.meta.url));

// Cabeçalhos que poderiam fazer a API acreditar em outra origem ou outro cliente: nunca repassados.
const CABECALHOS_REMOVIDOS = ['x-forwarded-for', 'x-forwarded-host', 'x-forwarded-proto', 'x-forwarded-port', 'x-forwarded-prefix', 'forwarded', 'x-real-ip'];

function limpar(req: ClientRequest) {
  for (const c of CABECALHOS_REMOVIDOS) req.removeHeader(c);
}

function proxy(ws: boolean): ProxyOptions {
  return {
    target: API,
    secure: false, // certificado de desenvolvimento do .NET
    changeOrigin: true,
    xfwd: false,
    ws,
    configure: (p) => {
      p.on('proxyReq', (req) => limpar(req));
      p.on('proxyReqWs', (req) => limpar(req));
    },
  };
}

export default defineConfig({
  plugins: [react()],
  root: raiz,
  server: {
    host: '127.0.0.1',
    port: 5173,
    strictPort: true,
    allowedHosts: ['127.0.0.1', 'localhost'],
    fs: {
      strict: true,
      allow: [raiz],
      deny: ['.env', '.env.*', '**/.env', '**/.env.*', '.local', '**/.local/**', '**/*.{crt,pem,key,pfx}', '**/.git/**'],
    },
    // A rota do hub vem antes de /laboratorio para o upgrade de WebSocket casar com ela.
    proxy: {
      '/laboratorio/tempo-real/hub': proxy(true),
      '/laboratorio': proxy(false),
      '/supervisao': proxy(false),
    },
  },
  preview: { host: '127.0.0.1', strictPort: true, allowedHosts: ['127.0.0.1', 'localhost'] },
  build: {
    outDir: 'dist',
    emptyOutDir: true,
    // CSP do laboratório: nada inline (nem data: para scripts e estilos) e nenhum recurso externo.
    assetsInlineLimit: 0,
    modulePreload: { polyfill: false },
    sourcemap: false,
    chunkSizeWarningLimit: 1000, // laboratório local; um pacote só simplifica a CSP
  },
  test: {
    environment: 'jsdom',
    globals: true,
    setupFiles: ['./src/testes/preparacao.ts'],
    include: ['src/**/*.test.{ts,tsx}'],
    restoreMocks: true,
  },
});
