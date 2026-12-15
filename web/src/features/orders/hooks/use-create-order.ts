import { useMutation, useQueryClient } from '@tanstack/react-query';

import { queryKeys } from '@/lib/constants/query-keys';
import { wasRefused } from '@/lib/http/api-error';

import { createOrder } from '../api/orders';

export function useCreateOrder() {
  const client = useQueryClient();

  return useMutation({
    mutationFn: createOrder,
    onSettled: (_, error) => {
      // Without a refusal the order may exist, and the user is asked to look for it in the list.
      // Not awaited: the answer of the creation does not depend on refreshing the list.
      if (!wasRefused(error)) {
        void client.invalidateQueries({ queryKey: queryKeys.orders.list });
      }
    },
  });
}
