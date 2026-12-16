import Link from 'next/link';
import { memo } from 'react';

import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table';
import { formatCurrency } from '@/lib/format-currency';
import { routes } from '@/lib/routes';

import { cn } from '@/lib/utils';

import { formatDateTime, shortId } from '../lib/format';
import { highlightFor } from '../lib/status';
import type { Order } from '../model/order';
import { StatusBadge } from './status-badge';

interface OrdersTableProps {
  orders: readonly Order[];
  changedIds: ReadonlySet<string>;
  /** The order the user has just created, while its confirmation is on the screen. */
  createdId?: string;
  labelledBy: string;
}

/**
 * Without room for every column, the secondary ones are hidden, and the first cell shows their data
 * instead. Only one of the two is displayed, so screen readers never find the same data twice.
 *
 * The room is the one of the table, not of the window, because the assistant may take part of it.
 */
export function OrdersTable({
  orders,
  changedIds,
  createdId,
  labelledBy,
}: OrdersTableProps) {
  return (
    <div className="@container overflow-hidden rounded-lg border bg-card">
      <Table
        aria-labelledby={labelledBy}
        className="table-fixed @min-[60rem]:[&_:is(td,th)]:px-4"
      >
        <TableHeader>
          <TableRow className="hover:bg-muted">
            <TableHead className="@3xl:w-26">Pedido</TableHead>
            <TableHead className="hidden @3xl:table-cell">Cliente</TableHead>
            <TableHead className="hidden @3xl:table-cell">Produto</TableHead>
            <TableHead className="hidden w-41 text-right @3xl:table-cell @min-[60rem]:w-44">
              Valor
            </TableHead>
            <TableHead className="w-33 @3xl:w-39 @min-[60rem]:w-42">
              Status
            </TableHead>
            <TableHead className="hidden w-30 @3xl:table-cell @min-[60rem]:w-42">
              Criado em
            </TableHead>
          </TableRow>
        </TableHeader>
        <TableBody>
          {orders.map((order) => (
            <OrderRow
              key={order.id}
              order={order}
              changed={changedIds.has(order.id)}
              created={order.id === createdId}
            />
          ))}
        </TableBody>
      </Table>
    </div>
  );
}

interface OrderRowProps {
  order: Order;
  changed: boolean;
  created: boolean;
}

/** Memoized because polling renders the list every 2 seconds, usually with no change in most rows. */
const OrderRow = memo(function OrderRow({
  order,
  changed,
  created,
}: OrderRowProps) {
  const amount = formatCurrency(order.amount);
  const createdAt = (
    <time dateTime={order.createdAt}>{formatDateTime(order.createdAt)}</time>
  );

  return (
    <TableRow
      className={cn(created && 'bg-accent')}
      data-highlight={changed ? highlightFor(order.version) : undefined}
    >
      <TableCell className="align-top @3xl:align-middle">
        <Link
          href={routes.order(order.id)}
          // Every visible row would otherwise request its page in advance.
          prefetch={false}
          className="inline-block py-1 font-mono text-[0.8125rem] font-medium text-primary underline underline-offset-4 hover:text-primary-hover"
        >
          <span className="sr-only">Ver pedido</span> {shortId(order.id)}
        </Link>
        <dl className="relative space-y-0.5 @3xl:hidden">
          <dt className="sr-only">Cliente</dt>
          <dd className="truncate font-medium">{order.customer}</dd>
          <dt className="sr-only">Produto</dt>
          <dd className="truncate">{order.product}</dd>
          <dt className="sr-only">Valor</dt>
          <dd className="font-mono text-[0.8125rem] font-medium">{amount}</dd>
          <dt className="sr-only">Criado em</dt>
          <dd className="text-muted-foreground">{createdAt}</dd>
        </dl>
      </TableCell>
      <TableCell className="hidden truncate font-medium @3xl:table-cell">
        {order.customer}
      </TableCell>
      <TableCell className="hidden truncate @3xl:table-cell">
        {order.product}
      </TableCell>
      <TableCell className="hidden text-right font-mono text-[0.8125rem] font-medium whitespace-nowrap @3xl:table-cell">
        {amount}
      </TableCell>
      <TableCell className="align-top @3xl:align-middle">
        <StatusBadge
          status={order.status}
          className="gap-1 px-2 text-xs @3xl:gap-1.5 @3xl:px-3 @3xl:text-[0.8125rem]"
        />
      </TableCell>
      <TableCell className="hidden text-muted-foreground @3xl:table-cell">
        {createdAt}
      </TableCell>
    </TableRow>
  );
});
