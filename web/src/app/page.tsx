import type { Metadata } from 'next';

import { AskAssistant } from '@/features/assistant/components/ask-assistant';
import { OrdersView } from '@/features/orders/components/orders-view';

export const metadata: Metadata = { title: 'Pedidos' };

export default function OrdersPage() {
  return <OrdersView actions={<AskAssistant />} />;
}
