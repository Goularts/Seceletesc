import { defineConfig, devices } from '@playwright/test';

/**
 * Ponta a ponta contra o servidor do laboratório já no ar (https://127.0.0.1:7443).
 * - Padrão: a interface roda no Vite (127.0.0.1:5173), que faz proxy da API, do cliente e do hub para o servidor.
 * - E2E_URL=https://127.0.0.1:7443: usa a interface compilada servida pelo próprio servidor (mesma origem, CSP real).
 */
const externo = process.env.E2E_URL;

export default defineConfig({
  testDir: './e2e',
  timeout: 60_000,
  expect: { timeout: 15_000 },
  fullyParallel: false,
  workers: 1,
  retries: 0,
  reporter: [['list']],
  use: {
    baseURL: externo ?? 'http://127.0.0.1:5173',
    ignoreHTTPSErrors: true,
    trace: 'off',
    screenshot: 'off',
    video: 'off',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
  webServer: externo
    ? undefined
    : { command: 'npm run dev', url: 'http://127.0.0.1:5173', reuseExistingServer: true, timeout: 60_000, stdout: 'ignore', stderr: 'pipe' },
});
