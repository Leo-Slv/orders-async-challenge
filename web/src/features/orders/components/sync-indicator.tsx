import { CircleCheck, RefreshCw, TriangleAlert } from 'lucide-react';

import { cn } from '@/lib/utils';

import { formatTime } from '../lib/format';

export type SyncState = 'active' | 'failed' | 'finished';

const STATES = {
  active: { icon: RefreshCw, text: 'Atualização automática ativa.' },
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
        state === 'failed' &&
          'rounded-md border border-current bg-warning px-3 py-2 text-warning-foreground',
      )}
    >
      <Icon aria-hidden className="mt-0.5 size-4 shrink-0" />
      <p>
        {/*
          Only failures and recoveries are announced. The time changes at every polling cycle, and the
          end of the updates comes with a status change, which is already announced.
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
