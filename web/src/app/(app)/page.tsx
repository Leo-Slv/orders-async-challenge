import type { Metadata } from 'next';

import { PageMain } from '@/components/page-main';
import { AssistantAction } from '@/features/assistant/components/assistant-action';
import { AssistantPanel } from '@/features/assistant/components/assistant-panel';
import { AssistantProvider } from '@/features/assistant/components/assistant-provider';
import { OrdersView } from '@/features/orders/components/orders-view';

export const metadata: Metadata = { title: 'Pedidos' };

export default function OrdersPage() {
  return (
    <AssistantProvider>
      <div className="flex items-start">
        <PageMain>
          <OrdersView actions={<AssistantAction />} />
        </PageMain>
        <AssistantPanel />
      </div>
    </AssistantProvider>
  );
}
