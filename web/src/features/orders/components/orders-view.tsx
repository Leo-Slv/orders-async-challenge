'use client';

import { Plus } from 'lucide-react';
import Link from 'next/link';
import { type ReactNode, useRef, useState } from 'react';

import { Notice } from '@/components/notice';
import { Button } from '@/components/ui/button';
import { Skeleton } from '@/components/ui/skeleton';
import { ErrorState } from '@/features/errors/components/error-state';
import { getErrorMessage } from '@/features/errors/lib/error-message';
import { formatCurrency } from '@/lib/format-currency';
import { routes } from '@/lib/routes';

import { useLoadFailure } from '../hooks/use-load-failure';
import { useOrders } from '../hooks/use-orders';
import { useStatusChanges } from '../hooks/use-status-changes';
import type { Order } from '../model/order';
import { useRealtimeStatus } from '../realtime/realtime-provider';
import { CreateOrderDialog } from './create-order-dialog';
import { OrdersTable } from './orders-table';
import { StatusAnnouncer } from './status-announcer';
import { SyncIndicator } from './sync-indicator';

const HEADING_ID = 'orders-heading';

interface OrdersViewProps {
  /** Shown next to the button that creates an order. */
  actions?: ReactNode;
}

export function OrdersView({ actions }: OrdersViewProps) {
  const query = useOrders();
  const realtime = useRealtimeStatus();
  const heading = useRef<HTMLHeadingElement>(null);
  const failure = useLoadFailure(query, heading);
  const { changes, changedIds, update } = useStatusChanges(query.data);
  const [dialogOpen, setDialogOpen] = useState(false);
  const [created, setCreated] = useState<Order | null>(null);
  const newOrderButton = useRef<HTMLButtonElement>(null);
  const focusTarget = useRef<HTMLButtonElement>(null);

  function openDialog(opener: HTMLButtonElement) {
    focusTarget.current = opener;
    setCreated(null);
    setDialogOpen(true);
  }

  function handleCreated(order: Order) {
    // The button of the empty list is about to disappear.
    focusTarget.current = newOrderButton.current;
    setCreated(order);
    setDialogOpen(false);
  }

  function returnFocus() {
    const target = focusTarget.current;
    (target?.isConnected ? target : newOrderButton.current)?.focus();
  }

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-4">
        <h1
          ref={heading}
          id={HEADING_ID}
          tabIndex={-1}
          className="text-[2rem]/10 font-semibold tracking-tight"
        >
          Pedidos
        </h1>
        <div className="relative flex flex-wrap gap-2">
          <Button
            ref={newOrderButton}
            onClick={(event) => openDialog(event.currentTarget)}
          >
            <Plus aria-hidden />
            Novo pedido
          </Button>
          {actions}
        </div>
      </div>

      <StatusAnnouncer changes={changes} update={update} />

      <div role="status" aria-live="polite" aria-label="Criação de pedido">
        {created && (
          <Notice variant="success">
            Pedido de {created.customer} criado, no valor de{' '}
            {formatCurrency(created.amount)}.{' '}
            <Link
              href={routes.order(created.id)}
              className="font-semibold underline underline-offset-4"
            >
              Ver pedido
            </Link>
          </Notice>
        )}
      </div>

      {query.data && (
        <SyncIndicator
          state={query.isError ? 'failed' : realtime}
          updatedAt={query.dataUpdatedAt}
        />
      )}

      {failure.error ? (
        <ErrorState
          title="Não foi possível carregar os pedidos"
          message={getErrorMessage(failure.error)}
          onRetry={failure.retry}
          retrying={failure.retrying}
          failedRetries={failure.failedRetries}
        />
      ) : !query.data ? (
        <OrdersSkeleton />
      ) : query.data.length === 0 ? (
        <div className="flex flex-col items-center gap-4 rounded-lg border bg-card px-4 py-12 text-center">
          <p className="text-muted-foreground">Ainda não há pedidos.</p>
          <Button
            variant="outline"
            onClick={(event) => openDialog(event.currentTarget)}
          >
            Criar o primeiro pedido
          </Button>
        </div>
      ) : (
        <OrdersTable
          orders={query.data}
          changedIds={changedIds}
          createdId={created?.id}
          labelledBy={HEADING_ID}
        />
      )}

      <CreateOrderDialog
        open={dialogOpen}
        onOpenChange={setDialogOpen}
        onCreated={handleCreated}
        onReturnFocus={returnFocus}
      />
    </div>
  );
}

function OrdersSkeleton() {
  return (
    <div role="status" className="rounded-lg border bg-card">
      <span className="sr-only">Carregando pedidos…</span>
      {Array.from({ length: 5 }, (_, row) => (
        <div key={row} className="border-b p-3 last:border-0">
          <Skeleton className="h-6" />
        </div>
      ))}
    </div>
  );
}
