import type { Metadata } from 'next';
import type { ReactNode } from 'react';

import { SiteHeader } from '@/components/site-header';
import { OrdersRealtimeProvider } from '@/features/orders/realtime/realtime-provider';
import { QueryProvider } from '@/lib/query/query-provider';

import './globals.css';

export const metadata: Metadata = {
  title: { default: 'OrderFlow', template: '%s · OrderFlow' },
  description: 'Sistema de gestão de pedidos com processamento assíncrono.',
};

export default function RootLayout({ children }: { children: ReactNode }) {
  return (
    <html lang="pt-BR">
      <body>
        <SiteHeader />
        <main className="mx-auto max-w-6xl px-4 py-8">
          <QueryProvider>
            <OrdersRealtimeProvider>{children}</OrdersRealtimeProvider>
          </QueryProvider>
        </main>
      </body>
    </html>
  );
}
