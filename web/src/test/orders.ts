import type { Order, OrderDetails } from '@/features/orders/model/order';

const INSTANTS = {
  Pending: '2026-12-15T13:45:30.123456Z',
  Processing: '2026-12-15T13:45:31.123456Z',
  Completed: '2026-12-15T13:45:36.123456Z',
};
const VERSIONS = { Pending: 1, Processing: 2, Completed: 3 };
const STATUSES = ['Pending', 'Processing', 'Completed'] as const;

export const ORDER_ID = '0193c8f2-7a1e-7c3b-9d54-2f6a8e1b0c47';
export const OTHER_ORDER_ID = '0193c8f2-7a1e-7c3b-9d54-2f6a8e1b0c48';

export function buildOrder(overrides: Partial<Order> = {}): Order {
  const status = overrides.status ?? 'Pending';

  return {
    id: ORDER_ID,
    customer: 'Maria Silva',
    product: 'Teclado',
    amount: 199.9,
    status,
    createdAt: INSTANTS.Pending,
    version: VERSIONS[status],
    ...overrides,
  };
}

export function buildOrderDetails(
  overrides: Partial<Order> = {},
): OrderDetails {
  const order = buildOrder(overrides);

  return {
    ...order,
    history: STATUSES.slice(0, order.version).map((status) => ({
      status,
      occurredAt: INSTANTS[status],
    })),
  };
}
