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
import { routes } from '@/lib/routes';

import { formatCurrency, formatDateTime, shortId } from '../lib/format';
import { highlightFor, type TrackedOrder } from '../lib/status';
import type { Order } from '../model/order';
import { StatusBadge } from './status-badge';

interface OrdersTableProps {
  orders: readonly Order[];
  changes: readonly TrackedOrder[];
  labelledBy: string;
}

/**
 * On narrow screens the secondary columns are hidden, and the first cell shows their data instead. Only
 * one of the two is displayed, so screen readers never find the same data twice.
 */
export function OrdersTable({ orders, changes, labelledBy }: OrdersTableProps) {
  const changedIds = new Set(changes.map((order) => order.id));

  return (
    <div className="rounded-lg border bg-card">
      <Table aria-labelledby={labelledBy} className="table-fixed">
        <TableHeader>
          <TableRow className="hover:bg-transparent">
            <TableHead className="md:w-22">Pedido</TableHead>
            <TableHead className="hidden md:table-cell">Cliente</TableHead>
            <TableHead className="hidden md:table-cell">Produto</TableHead>
            <TableHead className="hidden text-right md:table-cell md:w-38">
              Valor
            </TableHead>
            <TableHead className="w-32">Status</TableHead>
            <TableHead className="hidden md:table-cell md:w-34">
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
}

/** Memoized because polling renders the list every 2 seconds, usually with no change in most rows. */
const OrderRow = memo(function OrderRow({ order, changed }: OrderRowProps) {
  const amount = formatCurrency(order.amount);
  const createdAt = (
    <time dateTime={order.createdAt}>{formatDateTime(order.createdAt)}</time>
  );

  return (
    <TableRow
      data-highlight={changed ? highlightFor(order.version) : undefined}
    >
      <TableCell className="align-top md:align-middle">
        <Link
          href={routes.order(order.id)}
          // Every visible row would otherwise request its page in advance.
          prefetch={false}
          className="inline-block py-1 font-mono text-primary underline underline-offset-4"
        >
          <span className="sr-only">Ver pedido</span> {shortId(order.id)}
        </Link>
        <dl className="relative space-y-0.5 md:hidden">
          <dt className="sr-only">Cliente</dt>
          <dd className="truncate font-medium">{order.customer}</dd>
          <dt className="sr-only">Produto</dt>
          <dd className="truncate">{order.product}</dd>
          <dt className="sr-only">Valor</dt>
          <dd className="tabular-nums">{amount}</dd>
          <dt className="sr-only">Criado em</dt>
          <dd className="text-muted-foreground">{createdAt}</dd>
        </dl>
      </TableCell>
      <TableCell className="hidden truncate md:table-cell">
        {order.customer}
      </TableCell>
      <TableCell className="hidden truncate md:table-cell">
        {order.product}
      </TableCell>
      <TableCell className="hidden text-right whitespace-nowrap tabular-nums md:table-cell">
        {amount}
      </TableCell>
      <TableCell className="align-top md:align-middle">
        <StatusBadge status={order.status} />
      </TableCell>
      <TableCell className="hidden md:table-cell">{createdAt}</TableCell>
    </TableRow>
  );
});
