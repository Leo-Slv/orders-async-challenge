import {
  focusManager,
  hashKey,
  type QueryClient,
  type QueryKey,
} from '@tanstack/react-query';

import { queryKeys } from '@/lib/constants/query-keys';

import { isSettled } from '../lib/polling';
import type { Order, OrderDetails } from '../model/order';
import { orderStatusChangedSchema } from '../schemas/order-status-changed';

/** Reads again, from the API, what is on the screen. Queries of other screens are read when they open. */
export function createRefresher(client: QueryClient) {
  const waiting = new Set<string>();

  const fetchOnScreen = (queryKey: QueryKey) =>
    client.refetchQueries(
      { queryKey, exact: true, type: 'active' },
      // Joins a request in progress. Cancelling it would let a burst of messages prevent any from ending.
      { cancelRefetch: false },
    );

  /** At most one request in progress per query, plus one after it, however many calls there are. */
  async function refresh(queryKey: QueryKey) {
    const hash = hashKey(queryKey);
    if (waiting.has(hash)) {
      return;
    }

    if (client.isFetching({ queryKey, exact: true })) {
      // The API may have answered it before the change, so it does not count as a new reading.
      waiting.add(hash);
      await fetchOnScreen(queryKey);
      waiting.delete(hash);
    }

    // In the background nothing is read: TanStack Query does it when the tab is back.
    if (focusManager.isFocused() && !isSettledDetail(client, queryKey)) {
      await fetchOnScreen(queryKey);
    }
  }

  return {
    refreshAll() {
      for (const { queryKey } of client
        .getQueryCache()
        .findAll({ queryKey: queryKeys.orders.all, type: 'active' })) {
        void refresh(queryKey);
      }
    },

    handleMessage(message: unknown) {
      const result = orderStatusChangedSchema.safeParse(message);
      if (!result.success) {
        return;
      }

      const { orderId, version } = result.data;
      const isNews = (order: Order | undefined) =>
        !order || order.version < version;

      const listed = client
        .getQueryData<Order[]>(queryKeys.orders.list)
        ?.find((order) => order.id === orderId);
      if (isNews(listed)) {
        void refresh(queryKeys.orders.list);
      }

      const detail = queryKeys.orders.detail(orderId);
      if (isNews(client.getQueryData<OrderDetails>(detail))) {
        void refresh(detail);
      }
    },
  };
}

function isSettledDetail(client: QueryClient, queryKey: QueryKey): boolean {
  const state = client.getQueryState<OrderDetails | Order[]>(queryKey);

  return (
    state !== undefined &&
    !Array.isArray(state.data) &&
    isSettled({ data: state.data, error: state.error })
  );
}
