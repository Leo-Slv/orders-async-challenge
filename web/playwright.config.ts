import { defineConfig, devices } from '@playwright/test';

const ci = Boolean(process.env.CI);

/** Runs against a stack that is already up. The site must be opened at the origin the API allows. */
export default defineConfig({
  testDir: './e2e',
  fullyParallel: true,
  forbidOnly: ci,
  retries: ci ? 2 : 0,
  // Room for an order to be completed, which takes up to 45 seconds, plus the other steps of the test.
  timeout: 120_000,
  expect: { timeout: 15_000 },
  reporter: [['list'], ['html', { open: 'never' }]],
  use: {
    baseURL: process.env.E2E_BASE_URL ?? 'http://localhost:3000',
    trace: 'retain-on-failure',
  },
  projects: [
    { name: 'desktop', use: devices['Desktop Chrome'] },
    { name: 'mobile', use: devices['Pixel 7'] },
  ],
});
