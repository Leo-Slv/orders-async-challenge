import { defineConfig } from 'vitest/config';

export default defineConfig({
  resolve: { tsconfigPaths: true },
  test: {
    environment: 'jsdom',
    include: ['src/**/*.spec.{ts,tsx}'],
    setupFiles: ['./src/test/setup.ts'],
    env: { NEXT_PUBLIC_API_URL: 'http://localhost:8080' },
    unstubEnvs: true,
    unstubGlobals: true,
    restoreMocks: true,
  },
});
