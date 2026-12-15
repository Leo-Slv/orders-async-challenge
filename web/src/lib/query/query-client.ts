import { QueryClient, type QueryKey } from '@tanstack/react-query';

import { isTransient } from '@/lib/http/api-error';

const MAX_RETRIES = 2;

export function createQueryClient() {
  return new QueryClient({
    defaultOptions: {
      queries: {
        // A browser that reports being offline can still reach an API on localhost.
        networkMode: 'always',
        refetchOnWindowFocus: 'always',
      },
      mutations: { networkMode: 'always', retry: false },
    },
  });
}

/** Retries only until there is data. After that, the next polling cycle is already the new attempt. */
export function retryFirstLoad(client: QueryClient, queryKey: QueryKey) {
  return (failureCount: number, error: Error) =>
    failureCount < MAX_RETRIES &&
    isTransient(error) &&
    client.getQueryData(queryKey) === undefined;
}
