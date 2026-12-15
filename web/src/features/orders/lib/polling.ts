import { ACTIVE_POLLING_MS, IDLE_POLLING_MS } from '@/lib/constants/polling';
import { ApiError } from '@/lib/http/api-error';

import type { Order } from '../model/order';

interface OrderSnapshot {
  data: Pick<Order, 'status'> | undefined;
  error: unknown;
}

export function listPollingInterval(
  orders: readonly Pick<Order, 'status'>[] | undefined,
): number {
  return orders?.some((order) => order.status !== 'Completed')
    ? ACTIVE_POLLING_MS
    : IDLE_POLLING_MS;
}

export function orderPollingInterval(snapshot: OrderSnapshot): number | false {
  if (isSettled(snapshot)) {
    return false;
  }

  return snapshot.data ? ACTIVE_POLLING_MS : IDLE_POLLING_MS;
}

/** A completed order never changes again, and one that was not found will not appear. */
export function isSettled({ data, error }: OrderSnapshot): boolean {
  return data?.status === 'Completed' || isOrderNotFound(error);
}

/** An id that is not a UUID is refused as invalid, but to the user it is just another unknown order. */
export function isOrderNotFound(error: unknown): boolean {
  return (
    error instanceof ApiError &&
    (error.code === 'order_not_found' || error.code === 'validation_error')
  );
}
