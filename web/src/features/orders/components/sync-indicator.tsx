import { CircleCheck, RefreshCw, TriangleAlert, Zap } from 'lucide-react';

import { noticeVariants } from '@/components/notice';
import { cn } from '@/lib/utils';

import { formatTime } from '../lib/format';
import type { RealtimeStatus } from '../realtime/connection';

export type SyncState = RealtimeStatus | 'failed' | 'finished';

const STATES = {
  connecting: { icon: RefreshCw, text: 'Atualização automática ativa.' },
  connected: { icon: Zap, text: 'Atualização em tempo real ativa.' },
  disconnected: {
    icon: RefreshCw,
    text: 'Tempo real indisponível. Os dados são consultados periodicamente.',
  },
  failed: {
    icon: TriangleAlert,
    text: 'Não foi possível atualizar. Os dados podem estar desatualizados.',
  },
  finished: {
    icon: CircleCheck,
    text: 'Pedido finalizado, sem novas atualizações.',
  },
};

interface SyncIndicatorProps {
  state: SyncState;
  /** Timestamp of the last successful update. */
  updatedAt: number;
}

export function SyncIndicator({ state, updatedAt }: SyncIndicatorProps) {
  const { icon: Icon, text } = STATES[state];

  return (
    <div
      className={cn(
        'flex items-start gap-2 text-sm text-muted-foreground',
        state === 'failed' && noticeVariants({ variant: 'warning' }),
      )}
    >
      <Icon
        aria-hidden
        className={cn(
          'mt-0.5 size-4 shrink-0',
          state !== 'failed' && 'text-primary',
        )}
      />
      <p>
        {/*
          Only failures, recoveries and changes of mode are announced. The time changes at every update, and
          the end of the updates comes with a status change, which is already announced.
        */}
        <span role="status" aria-live="polite" aria-label="Atualização">
          {state !== 'finished' && text}
        </span>
        {state === 'finished' && text} Última atualização às{' '}
        {formatTime(updatedAt)}.
      </p>
    </div>
  );
}
