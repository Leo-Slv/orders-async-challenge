import type { ReactNode } from 'react';

import { SiteHeader } from '@/components/site-header';
import { OrdersRealtimeProvider } from '@/features/orders/realtime/realtime-provider';
import { QueryProvider } from '@/lib/query/query-provider';

/** Everything that talks to the API. The pages of the other group have no access to it. */
export default function AppLayout({ children }: { children: ReactNode }) {
  return (
    <>
      <SiteHeader />
      <QueryProvider>
        <OrdersRealtimeProvider>{children}</OrdersRealtimeProvider>
      </QueryProvider>
    </>
  );
}
