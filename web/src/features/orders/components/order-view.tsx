'use client';

import { ArrowLeft } from 'lucide-react';
import Link from 'next/link';
import { type ReactNode, useMemo, useRef } from 'react';

import { Skeleton } from '@/components/ui/skeleton';
import { ErrorState } from '@/features/errors/components/error-state';
import { NotFoundState } from '@/features/errors/components/not-found-state';
import { getErrorMessage } from '@/features/errors/lib/error-message';
import { formatCurrency } from '@/lib/format-currency';
import { routes } from '@/lib/routes';

import { useLoadFailure } from '../hooks/use-load-failure';
import { useOrder } from '../hooks/use-order';
import { useStatusChanges } from '../hooks/use-status-changes';
import { formatDateTimeWithSeconds } from '../lib/format';
import { isOrderNotFound } from '../lib/polling';
import type { OrderDetails } from '../model/order';
import type { RealtimeStatus } from '../realtime/connection';
import { useRealtimeStatus } from '../realtime/realtime-provider';
import { StatusAnnouncer } from './status-announcer';
import { StatusBadge } from './status-badge';
import { StatusTimeline } from './status-timeline';
import { SyncIndicator, type SyncState } from './sync-indicator';

export function OrderView({ id }: { id: string }) {
  const query = useOrder(id);
  const realtime = useRealtimeStatus();
  const order = query.data;
  const heading = useRef<HTMLHeadingElement>(null);
  const failure = useLoadFailure(query, heading);
  const { changes, update } = useStatusChanges(
    useMemo(() => order && [order], [order]),
  );

  if (isOrderNotFound(query.error)) {
    return (
      <NotFoundState
        headingRef={heading}
        title="Pedido não encontrado"
        message="Confira o endereço ou procure o pedido na lista."
      />
    );
  }

  return (
    <div className="max-w-6xl space-y-4">
      <Link
        href={routes.orders}
        className="inline-flex items-center gap-1 py-1 text-sm font-medium text-primary underline underline-offset-4 hover:text-primary-hover"
      >
        <ArrowLeft aria-hidden className="size-4" />
        Todos os pedidos
      </Link>
      <h1
        ref={heading}
        tabIndex={-1}
        className="text-[2rem]/10 font-semibold tracking-tight"
      >
        Detalhe do pedido
      </h1>

      <StatusAnnouncer changes={changes} update={update} />

      {failure.error ? (
        <ErrorState
          title="Não foi possível carregar o pedido"
          message={getErrorMessage(failure.error)}
          onRetry={failure.retry}
          retrying={failure.retrying}
          failedRetries={failure.failedRetries}
        />
      ) : !order ? (
        <div role="status" className="space-y-4">
          <span className="sr-only">Carregando pedido…</span>
          <Skeleton className="h-48" />
          <Skeleton className="h-48" />
        </div>
      ) : (
        <>
          <SyncIndicator
            state={syncStateOf(order, query.isError, realtime)}
            updatedAt={query.dataUpdatedAt}
          />
          <div className="grid items-start gap-4 lg:grid-cols-2">
            <OrderAttributes order={order} />
            <section className="space-y-4 rounded-lg border bg-card p-4 sm:p-6">
              <h2 className="text-xl font-semibold">Linha do tempo</h2>
              <StatusTimeline order={order} changed={changes.length > 0} />
            </section>
          </div>
        </>
      )}
    </div>
  );
}

function syncStateOf(
  order: OrderDetails,
  failed: boolean,
  realtime: RealtimeStatus,
): SyncState {
  if (failed) {
    return 'failed';
  }

  return order.status === 'Completed' ? 'finished' : realtime;
}

function OrderAttributes({ order }: { order: OrderDetails }) {
  return (
    <section className="space-y-4 rounded-lg border bg-card p-4 sm:p-6">
      <h2 className="text-xl font-semibold">Dados do pedido</h2>
      <dl className="space-y-3 text-sm">
        <Attribute label="Pedido">
          <span className="font-mono font-medium">{order.id}</span>
        </Attribute>
        <Attribute label="Cliente">{order.customer}</Attribute>
        <Attribute label="Produto">{order.product}</Attribute>
        <Attribute label="Valor">
          <span className="font-mono font-medium">
            {formatCurrency(order.amount)}
          </span>
        </Attribute>
        <Attribute label="Status">
          <StatusBadge status={order.status} />
        </Attribute>
        <Attribute label="Criado em">
          <time dateTime={order.createdAt}>
            {formatDateTimeWithSeconds(order.createdAt)}
          </time>
        </Attribute>
      </dl>
    </section>
  );
}

function Attribute({
  label,
  children,
}: {
  label: string;
  children: ReactNode;
}) {
  return (
    <div>
      <dt className="text-muted-foreground">{label}</dt>
      <dd className="wrap-anywhere">{children}</dd>
    </div>
  );
}
