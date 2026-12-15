import type { NextConfig } from 'next';

// Pins the root to web/. Otherwise Next.js may infer a parent folder from a
// stray lockfile and emit server.js in a subfolder of .next/standalone.
const root = import.meta.dirname;

const nextConfig: NextConfig = {
  output: 'standalone',
  // Guidelines live in CLAUDE.md; stops `next dev` from generating AGENTS.md.
  agentRules: false,
  experimental: { agentUpgrade: false },
  outputFileTracingRoot: root,
  turbopack: { root },
};

export default nextConfig;
