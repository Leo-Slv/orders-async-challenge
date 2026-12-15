import { QueryObserver } from '@tanstack/react-query';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { queryKeys } from '@/lib/constants/query-keys';
import { ApiError } from '@/lib/http/api-error';
import { createQueryClient } from '@/lib/query/query-client';
import { buildOrder, buildOrderDetails, ORDER_ID } from '@/test/orders';

import type { Order, OrderDetails } from '../model/order';
import { createRefresher } from './refresher';

const UNKNOWN_ID = '0193c8f2-7a1e-7c3b-9d54-000000000000';

let client: ReturnType<typeof createQueryClient>;
let refresher: ReturnType<typeof createRefresher>;
let cleanups: (() => void)[];

beforeEach(() => {
  vi.useFakeTimers();
  client = createQueryClient();
  refresher = createRefresher(client);
  cleanups = [];
});

afterEach(() => {
  cleanups.forEach((cleanup) => cleanup());
  client.clear();
  vi.useRealTimers();
});

const settle = () => vi.advanceTimersByTimeAsync(0);

/** A query on the screen whose requests are answered by the test, one at a time. */
function open<T>(queryKey: readonly unknown[], cached?: T) {
  if (cached !== undefined) {
    client.setQueryData(queryKey, cached);
  }
  const requests: PromiseWithResolvers<T>[] = [];
  const signals: AbortSignal[] = [];
  const observer = new QueryObserver<T>(client, {
    queryKey,
    queryFn: ({ signal }) => {
      const request = Promise.withResolvers<T>();
      requests.push(request);
      signals.push(signal);

      return request.promise;
    },
    staleTime: Infinity,
    retry: false,
  });
  cleanups.push(observer.subscribe(() => {}));

  return {
    requests,
    signals,
    async answer(data: T) {
      requests.at(-1)?.resolve(data);
      await settle();
    },
    async fail(error: Error) {
      requests.at(-1)?.reject(error);
      await settle();
    },
  };
}

const openList = (...orders: Order[]) =>
  open<Order[]>(queryKeys.orders.list, orders);
const openDetail = (order?: OrderDetails, id = ORDER_ID) =>
  open<OrderDetails>(queryKeys.orders.detail(id), order);

async function receive(version: number, orderId = ORDER_ID) {
  refresher.handleMessage({ orderId, version });
  await settle();
}

describe('a message', () => {
  it('reads again the list and the details of that order only', async () => {
    const list = openList(buildOrder());
    const detail = openDetail(buildOrderDetails());
    const other = openDetail(buildOrderDetails({ id: UNKNOWN_ID }), UNKNOWN_ID);
    await receive(2);

    expect(list.requests).toHaveLength(1);
    expect(detail.requests).toHaveLength(1);
    expect(other.requests).toHaveLength(0);
  });

  it.each([2, 1])(
    'is ignored when version %i arrives and the screen has the second',
    async (version) => {
      const list = openList(buildOrder({ status: 'Processing' }));
      const detail = openDetail(buildOrderDetails({ status: 'Processing' }));
      await receive(version);

      expect(list.requests).toHaveLength(0);
      expect(detail.requests).toHaveLength(0);
    },
  );

  it('is compared with what each screen has', async () => {
    const list = openList(buildOrder());
    const detail = openDetail(buildOrderDetails({ status: 'Processing' }));
    await receive(2);

    expect(list.requests).toHaveLength(1);
    expect(detail.requests).toHaveLength(0);
  });

  it('does not bring an old version back when the order is swapped', async () => {
    const list = openList(buildOrder());
    await receive(3);
    await list.answer([buildOrder({ status: 'Completed' })]);
    await receive(2);

    expect(list.requests).toHaveLength(1);
    expect(client.getQueryData<Order[]>(queryKeys.orders.list)).toEqual([
      buildOrder({ status: 'Completed' }),
    ]);
  });

  it('reads the list again for an order that is not in it yet', async () => {
    const list = openList(buildOrder());
    await receive(2, UNKNOWN_ID);

    expect(list.requests).toHaveLength(1);
  });

  it('finds the details opened by an address in upper case', async () => {
    const detail = openDetail(buildOrderDetails(), ORDER_ID.toUpperCase());
    await receive(2);

    expect(detail.requests).toHaveLength(1);
  });

  it.each([
    ['nothing', undefined],
    ['another type', 'text'],
    ['no version', { orderId: ORDER_ID }],
    ['an invalid id', { orderId: 'abc', version: 2 }],
    ['an invalid version', { orderId: ORDER_ID, version: '2' }],
    ['a version that does not exist', { orderId: ORDER_ID, version: 0 }],
  ])('is ignored with %s', async (_, message) => {
    const list = openList(buildOrder());
    refresher.handleMessage(message);
    await settle();

    expect(list.requests).toHaveLength(0);
  });

  it('does not read what is not on the screen', async () => {
    client.setQueryData(queryKeys.orders.list, [buildOrder()]);
    const detail = openDetail(buildOrderDetails());
    await receive(2);

    expect(detail.requests).toHaveLength(1);
    expect(client.isFetching({ queryKey: queryKeys.orders.list })).toBe(0);
  });
});

describe('grouping', () => {
  it('has one request in progress and only one more after a burst', async () => {
    const list = openList(buildOrder());
    for (let message = 0; message < 50; message++) {
      await receive(2 + (message % 2));
    }
    expect(list.requests).toHaveLength(1);
    expect(list.signals[0]?.aborted).toBe(false);

    await list.answer([buildOrder({ status: 'Processing' })]);
    expect(list.requests).toHaveLength(2);

    await list.answer([buildOrder({ status: 'Completed' })]);
    expect(list.requests).toHaveLength(2);
  });

  it('keeps the limit when messages arrive during the second request too', async () => {
    const list = openList(buildOrder());
    await receive(2);
    await receive(2);
    await list.answer([buildOrder()]);
    expect(list.requests).toHaveLength(2);

    await receive(3);
    await receive(3);
    expect(list.requests).toHaveLength(2);
    await list.answer([buildOrder({ status: 'Processing' })]);
    expect(list.requests).toHaveLength(3);
    await list.answer([buildOrder({ status: 'Completed' })]);
    expect(list.requests).toHaveLength(3);
  });

  it('does not trust a request that polling had already started', async () => {
    const list = openList(buildOrder());
    void client.refetchQueries({ queryKey: queryKeys.orders.list });
    await receive(2);
    expect(list.requests).toHaveLength(1);
    expect(list.signals[0]?.aborted).toBe(false);

    await list.answer([buildOrder()]);
    expect(list.requests).toHaveLength(2);
  });

  it('reads again after a request that failed', async () => {
    const list = openList(buildOrder());
    await receive(2);
    await receive(3);
    await list.fail(new Error('failed'));

    expect(list.requests).toHaveLength(2);
  });

  it('does not make a query wait for another', async () => {
    const list = openList(buildOrder());
    const detail = openDetail(buildOrderDetails());
    await receive(2);
    await receive(3);
    await detail.answer(buildOrderDetails({ status: 'Processing' }));

    expect(detail.requests).toHaveLength(2);
    expect(list.requests).toHaveLength(1);
  });

  it('stops when the request in progress already brought the order completed', async () => {
    const detail = openDetail(buildOrderDetails());
    await receive(2);
    await receive(3);
    await detail.answer(buildOrderDetails({ status: 'Completed' }));

    expect(detail.requests).toHaveLength(1);
  });
});

describe('in the background', () => {
  const visibility = () => vi.spyOn(document, 'visibilityState', 'get');

  it('reads nothing', async () => {
    const list = openList(buildOrder());
    visibility().mockReturnValue('hidden');
    await receive(2);
    refresher.refreshAll();
    await settle();

    expect(list.requests).toHaveLength(0);
  });

  it('still notices a request that became old if the tab is back before its end', async () => {
    const list = openList(buildOrder());
    void client.refetchQueries({ queryKey: queryKeys.orders.list });
    const state = visibility().mockReturnValue('hidden');
    await receive(2);
    state.mockReturnValue('visible');
    await list.answer([buildOrder()]);

    expect(list.requests).toHaveLength(2);
  });
});

describe('refreshAll', () => {
  it('reads again everything on the screen', async () => {
    const list = openList(buildOrder({ status: 'Completed' }));
    const detail = openDetail(buildOrderDetails());
    refresher.refreshAll();
    await settle();

    expect(list.requests).toHaveLength(1);
    expect(detail.requests).toHaveLength(1);
  });

  it('never reads a completed order again', async () => {
    const detail = openDetail(buildOrderDetails({ status: 'Completed' }));
    refresher.refreshAll();
    await settle();

    expect(detail.requests).toHaveLength(0);
  });

  it('never reads an order that was not found again', async () => {
    const detail = openDetail(undefined);
    await detail.fail(new ApiError({ status: 404, code: 'order_not_found' }));
    expect(detail.requests).toHaveLength(1);
    refresher.refreshAll();
    await receive(2);

    expect(detail.requests).toHaveLength(1);
  });
});
