import { describe, expect, it } from 'vitest';

import { ApiError } from '@/lib/http/api-error';

import { listPollingInterval, orderPollingInterval } from './polling';

const pending = { status: 'Pending' } as const;
const processing = { status: 'Processing' } as const;
const completed = { status: 'Completed' } as const;

describe('listPollingInterval', () => {
  it.each([
    ['some pending order', [completed, pending], 2_000],
    ['some order in processing', [processing], 2_000],
    ['only completed orders', [completed, completed], 10_000],
    ['no orders', [], 10_000],
    ['no data', undefined, 10_000],
  ])('with %s', (_, orders, interval) => {
    expect(listPollingInterval(orders)).toBe(interval);
  });
});

describe('orderPollingInterval', () => {
  const networkError = new ApiError({ status: null, code: 'network_error' });

  it.each([
    ['a pending order', pending, null, 2_000],
    ['an order in processing', processing, null, 2_000],
    ['a failed update', processing, networkError, 2_000],
    ['a failed first load', undefined, networkError, 10_000],
    ['a completed order', completed, null, false],
    [
      'an unknown order',
      undefined,
      new ApiError({ status: 404, code: 'order_not_found' }),
      false,
    ],
    [
      'an id that is not a UUID',
      undefined,
      new ApiError({ status: 400, code: 'validation_error' }),
      false,
    ],
  ])('with %s', (_, data, error, interval) => {
    expect(orderPollingInterval({ data, error })).toBe(interval);
  });
});
