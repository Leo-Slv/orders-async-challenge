import { describe, expect, it } from 'vitest';

import { ApiError } from '@/lib/http/api-error';

import { listPollingInterval, orderPollingInterval } from './polling';

const pending = { status: 'Pending' } as const;
const processing = { status: 'Processing' } as const;
const completed = { status: 'Completed' } as const;

const networkError = new ApiError({ status: null, code: 'network_error' });
const notFound = new ApiError({ status: 404, code: 'order_not_found' });
const invalidId = new ApiError({ status: 400, code: 'validation_error' });

describe('listPollingInterval', () => {
  // The last column is the interval with a real-time connection.
  it.each([
    ['some pending order', [completed, pending], null, 2_000, 30_000],
    ['some order in processing', [processing], null, 2_000, 30_000],
    ['only completed orders', [completed, completed], null, 10_000, 30_000],
    ['no orders', [], null, 10_000, 30_000],
    ['no data', undefined, null, 10_000, 10_000],
    ['a failed first load', undefined, networkError, 10_000, 10_000],
    ['a failed update', [pending], networkError, 2_000, 2_000],
    [
      'a failed update, all completed',
      [completed],
      networkError,
      10_000,
      10_000,
    ],
  ])('with %s', (_, data, error, polling, connected) => {
    expect(listPollingInterval({ data, error }, 'connecting')).toBe(polling);
    expect(listPollingInterval({ data, error }, 'disconnected')).toBe(polling);
    expect(listPollingInterval({ data, error }, 'connected')).toBe(connected);
  });
});

describe('orderPollingInterval', () => {
  it.each([
    ['a pending order', pending, null, 2_000, 30_000],
    ['an order in processing', processing, null, 2_000, 30_000],
    ['a failed update', processing, networkError, 2_000, 2_000],
    ['no data', undefined, null, 10_000, 10_000],
    ['a failed first load', undefined, networkError, 10_000, 10_000],
    ['a completed order', completed, null, false, false],
    ['an unknown order', undefined, notFound, false, false],
    ['an id that is not a UUID', undefined, invalidId, false, false],
  ])('with %s', (_, data, error, polling, connected) => {
    expect(orderPollingInterval({ data, error }, 'connecting')).toBe(polling);
    expect(orderPollingInterval({ data, error }, 'disconnected')).toBe(polling);
    expect(orderPollingInterval({ data, error }, 'connected')).toBe(connected);
  });
});
