import type { Metadata } from 'next';
import type { ReactNode } from 'react';

import '@fontsource-variable/inter/index.css';
import '@fontsource-variable/jetbrains-mono/index.css';
import './globals.css';

export const metadata: Metadata = {
  title: { default: 'OrderFlow', template: '%s · OrderFlow' },
  description: 'Sistema de gestão de pedidos com processamento assíncrono.',
};

export default function RootLayout({ children }: { children: ReactNode }) {
  return (
    <html lang="pt-BR">
      <body>{children}</body>
    </html>
  );
}
