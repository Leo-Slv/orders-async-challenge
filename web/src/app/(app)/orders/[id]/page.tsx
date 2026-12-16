import type { Metadata } from 'next';

import { PageMain } from '@/components/page-main';
import { OrderView } from '@/features/orders/components/order-view';

export const metadata: Metadata = { title: 'Detalhe do pedido' };

export default async function OrderPage({ params }: PageProps<'/orders/[id]'>) {
  const { id } = await params;

  // The key discards the state of one order when the route moves to another.
  return (
    <PageMain>
      <OrderView key={id} id={id} />
    </PageMain>
  );
}
