'use client';

import { useQueryClient } from '@tanstack/react-query';
import {
  createContext,
  type ReactNode,
  useContext,
  useEffect,
  useState,
} from 'react';

import { openConnection, type RealtimeStatus } from './connection';
import { createRefresher } from './refresher';

const RealtimeContext = createContext<RealtimeStatus>('connecting');

export const useRealtimeStatus = () => useContext(RealtimeContext);

/** Owns the only connection of the tab, so it must stay mounted during the navigation between pages. */
export function OrdersRealtimeProvider({ children }: { children: ReactNode }) {
  const client = useQueryClient();
  const [status, setStatus] = useState<RealtimeStatus>('connecting');

  useEffect(() => {
    const { refreshAll, handleMessage } = createRefresher(client);

    return openConnection({
      onStatusChange: (next) => {
        setStatus(next);
        if (next === 'connected') {
          // Messages sent while there was no connection are lost.
          refreshAll();
        }
      },
      onMessage: handleMessage,
    });
  }, [client]);

  return <RealtimeContext value={status}>{children}</RealtimeContext>;
}
