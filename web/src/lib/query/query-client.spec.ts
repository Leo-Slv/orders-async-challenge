import { describe, expect, it } from 'vitest';

import { ApiError } from '@/lib/http/api-error';

import { createQueryClient, retryFirstLoad } from './query-client';

const key = ['key'];
const networkError = new ApiError({ status: null, code: 'network_error' });

describe('retryFirstLoad', () => {
  it('retries a transient failure at most twice', () => {
    const retry = retryFirstLoad(createQueryClient(), key);

    expect([0, 1, 2].map((count) => retry(count, networkError))).toEqual([
      true,
      true,
      false,
    ]);
  });

  it('does not retry a refused request', () => {
    const retry = retryFirstLoad(createQueryClient(), key);

    expect(retry(0, new ApiError({ status: 404, code: 'x' }))).toBe(false);
  });

  it('does not retry once there is data', () => {
    const client = createQueryClient();
    client.setQueryData(key, []);

    expect(retryFirstLoad(client, key)(0, networkError)).toBe(false);
  });
});

it('keeps working when the browser reports being offline, and never repeats a mutation', () => {
  const { queries, mutations } = createQueryClient().getDefaultOptions();

  expect(queries?.networkMode).toBe('always');
  expect(mutations).toEqual({ networkMode: 'always', retry: false });
});
