import {
  ACTIVE_POLLING_MS,
  CHECK_POLLING_MS,
  IDLE_POLLING_MS,
} from '@/lib/constants/polling';
import { ApiError } from '@/lib/http/api-error';

import type { Order } from '../model/order';
import type { RealtimeStatus } from '../realtime/connection';

interface Snapshot<T> {
  data: T | undefined;
  error: unknown;
}

type ListSnapshot = Snapshot<readonly Pick<Order, 'status'>[]>;
type OrderSnapshot = Snapshot<Pick<Order, 'status'>>;

export function listPollingInterval(
  snapshot: ListSnapshot,
  realtime: RealtimeStatus,
): number {
  if (isCheckEnough(snapshot, realtime)) {
    return CHECK_POLLING_MS;
  }

  return snapshot.data?.some((order) => order.status !== 'Completed')
    ? ACTIVE_POLLING_MS
    : IDLE_POLLING_MS;
}

export function orderPollingInterval(
  snapshot: OrderSnapshot,
  realtime: RealtimeStatus,
): number | false {
  if (isSettled(snapshot)) {
    return false;
  }

  if (isCheckEnough(snapshot, realtime)) {
    return CHECK_POLLING_MS;
  }

  return snapshot.data ? ACTIVE_POLLING_MS : IDLE_POLLING_MS;
}

/** The messages say when to read again, but a reading that failed is repeated without waiting for one. */
function isCheckEnough(
  { data, error }: Snapshot<unknown>,
  realtime: RealtimeStatus,
): boolean {
  return realtime === 'connected' && data !== undefined && !error;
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
