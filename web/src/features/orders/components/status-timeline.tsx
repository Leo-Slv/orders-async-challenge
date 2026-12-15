import { cn } from '@/lib/utils';

import { formatDateTimeWithSeconds } from '../lib/format';
import { highlightFor } from '../lib/status';
import type { OrderDetails } from '../model/order';
import { ORDER_STATUSES } from '../schemas/order';
import { StatusBadge } from './status-badge';

interface StatusTimelineProps {
  order: Pick<OrderDetails, 'status' | 'version' | 'history'>;
  changed: boolean;
}

/** Shows only what the history recorded; a step that is not there has not happened yet. */
export function StatusTimeline({ order, changed }: StatusTimelineProps) {
  return (
    <ol className="space-y-2">
      {ORDER_STATUSES.map((status) => {
        const occurredAt = order.history.find(
          (change) => change.status === status,
        )?.occurredAt;
        const current = status === order.status;

        return (
          <li
            key={status}
            aria-current={current ? 'step' : undefined}
            data-highlight={
              changed && current ? highlightFor(order.version) : undefined
            }
            className={cn(
              'flex flex-wrap items-center gap-x-4 gap-y-1 rounded-md border p-3',
              current && 'border-primary',
              !occurredAt && 'border-dashed',
            )}
          >
            <StatusBadge status={status} future={!occurredAt} />
            {current && <span className="text-sm font-medium">Atual</span>}
            <span className="ml-auto text-sm text-muted-foreground">
              {occurredAt ? (
                <time dateTime={occurredAt} className="tabular-nums">
                  {formatDateTimeWithSeconds(occurredAt)}
                </time>
              ) : (
                'Ainda não ocorreu'
              )}
            </span>
          </li>
        );
      })}
    </ol>
  );
}
