import { formatCurrency } from '@/lib/format-currency';

import type { QueryResult } from '../model/answer';

export interface ResultLine {
  label: string;
  value: string;
}

const PERIODS = {
  Today: 'hoje',
  ThisMonth: 'neste mês',
  AllTime: 'em todo o período',
};

const number = new Intl.NumberFormat('pt-BR', { maximumFractionDigits: 2 });

export function describeResult(result: QueryResult): ResultLine[] {
  switch (result.query) {
    case 'CreatedOrders':
      return [
        {
          label: `Pedidos criados ${PERIODS[result.period]}`,
          value: number.format(result.count),
        },
      ];
    case 'OrdersByStatus':
      return [
        { label: 'Pendentes agora', value: number.format(result.pending) },
        { label: 'Processando agora', value: number.format(result.processing) },
        {
          label: 'Finalizados até agora',
          value: number.format(result.completed),
        },
      ];
    case 'ApprovalTime':
      return [
        completedIn(result),
        {
          label: 'Tempo médio de aprovação',
          value:
            result.averageSeconds === null
              ? 'Sem dados'
              : formatDuration(result.averageSeconds),
        },
      ];
    case 'CompletedTotal':
      return [
        completedIn(result),
        { label: 'Valor total', value: formatCurrency(result.total) },
      ];
  }
}

function completedIn({
  period,
  count,
}: Extract<QueryResult, { query: 'ApprovalTime' | 'CompletedTotal' }>) {
  return {
    label: `Pedidos finalizados ${PERIODS[period]}`,
    value: number.format(count),
  };
}

function formatDuration(seconds: number): string {
  if (seconds < 60) {
    return `${number.format(seconds)} s`;
  }

  const total = Math.round(seconds);
  const hours = Math.floor(total / 3600);
  const rest = `${Math.floor((total % 3600) / 60)} min ${total % 60} s`;

  return hours > 0 ? `${number.format(hours)} h ${rest}` : rest;
}
