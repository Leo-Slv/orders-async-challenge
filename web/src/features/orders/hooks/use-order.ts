import { useQuery, useQueryClient } from '@tanstack/react-query';

import { queryKeys } from '@/lib/constants/query-keys';
import { retryFirstLoad } from '@/lib/query/query-client';

import { getOrder } from '../api/orders';
import { isSettled, orderPollingInterval } from '../lib/polling';
import { useRealtimeStatus } from '../realtime/realtime-provider';

export function useOrder(id: string) {
  const client = useQueryClient();
  const realtime = useRealtimeStatus();
  const queryKey = queryKeys.orders.detail(id);

  return useQuery({
    queryKey,
    queryFn: ({ signal }) => getOrder(id, signal),
    refetchInterval: (query) => orderPollingInterval(query.state, realtime),
    refetchOnWindowFocus: (query) =>
      isSettled(query.state) ? false : 'always',
    staleTime: (query) => (isSettled(query.state) ? Infinity : 0),
    retry: retryFirstLoad(client, queryKey),
  });
}
