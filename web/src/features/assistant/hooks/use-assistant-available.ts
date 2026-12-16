import { useQuery } from '@tanstack/react-query';

import { IDLE_POLLING_MS } from '@/lib/constants/polling';
import { queryKeys } from '@/lib/constants/query-keys';

import { getAssistant } from '../api/assistant';

/** False until the API confirms it. */
export function useAssistantAvailable(): boolean {
  const { data } = useQuery({
    queryKey: queryKeys.assistant,
    queryFn: ({ signal }) => getAssistant(signal),
    retry: false,
    // It only changes when the API restarts, so it is repeated only while there is no answer.
    refetchInterval: (query) => (query.state.data ? false : IDLE_POLLING_MS),
  });

  return data?.available ?? false;
}
