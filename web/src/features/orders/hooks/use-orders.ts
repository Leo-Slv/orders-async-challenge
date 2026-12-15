import { useQuery, useQueryClient } from '@tanstack/react-query';

import { queryKeys } from '@/lib/constants/query-keys';
import { retryFirstLoad } from '@/lib/query/query-client';

import { listOrders } from '../api/orders';
import { listPollingInterval } from '../lib/polling';
import { useRealtimeStatus } from '../realtime/realtime-provider';

export function useOrders() {
  const client = useQueryClient();
  const realtime = useRealtimeStatus();
  const queryKey = queryKeys.orders.list;

  return useQuery({
    queryKey,
    queryFn: ({ signal }) => listOrders(signal),
    refetchInterval: (query) => listPollingInterval(query.state, realtime),
    retry: retryFirstLoad(client, queryKey),
  });
}
