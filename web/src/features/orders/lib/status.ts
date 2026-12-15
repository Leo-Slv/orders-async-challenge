import type { Order, OrderStatus } from '../model/order';

export const STATUS_LABELS: Record<OrderStatus, string> = {
  Pending: 'Pendente',
  Processing: 'Processando',
  Completed: 'Finalizado',
};

export type TrackedOrder = Pick<
  Order,
  'id' | 'customer' | 'status' | 'version'
>;

/** The orders that advanced since the previous update. New orders did not change, they appeared. */
export function findStatusChanges(
  previous: readonly TrackedOrder[],
  current: readonly TrackedOrder[],
): TrackedOrder[] {
  const versions = new Map(previous.map((order) => [order.id, order.version]));

  return current.filter(
    (order) => order.version > (versions.get(order.id) ?? Infinity),
  );
}

export function describeStatusChanges(
  changes: readonly TrackedOrder[],
): string | null {
  const [first] = changes;
  if (!first) {
    return null;
  }

  return changes.length === 1
    ? `Pedido de ${first.customer}: ${STATUS_LABELS[first.status]}`
    : `${changes.length} pedidos mudaram de status`;
}

/** Value of data-highlight. It alternates so that consecutive changes restart the animation. */
export function highlightFor(version: number): 'odd' | 'even' {
  return version % 2 === 0 ? 'even' : 'odd';
}
