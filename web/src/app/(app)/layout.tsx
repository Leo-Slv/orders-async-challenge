import type { ReactNode } from 'react';

import { SiteHeader } from '@/components/site-header';
import { RequireSession } from '@/features/auth/components/require-session';
import { UserMenu } from '@/features/auth/components/user-menu';
import { OrdersRealtimeProvider } from '@/features/orders/realtime/realtime-provider';
import { QueryProvider } from '@/lib/query/query-provider';

/** Everything that needs a session. Each one has its own data and connection, which end with it. */
export default function AppLayout({ children }: { children: ReactNode }) {
  return (
    <>
      <SiteHeader>
        <UserMenu />
      </SiteHeader>
      <RequireSession>
        <QueryProvider>
          <OrdersRealtimeProvider>{children}</OrdersRealtimeProvider>
        </QueryProvider>
      </RequireSession>
    </>
  );
}
