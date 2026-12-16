import { expect, it } from 'vitest';

import { describeResult } from './describe-result';

const text = (...result: Parameters<typeof describeResult>) =>
  describeResult(...result).map(
    ({ label, value }) => `${label}: ${value.replace(/\s/g, ' ')}`,
  );

it('describes every result with its period', () => {
  expect(
    text({ query: 'CreatedOrders', period: 'Today', count: 1234 }),
  ).toEqual(['Pedidos criados hoje: 1.234']);
  expect(
    text({ query: 'OrdersByStatus', pending: 1, processing: 2, completed: 3 }),
  ).toEqual([
    'Pendentes agora: 1',
    'Processando agora: 2',
    'Finalizados até agora: 3',
  ]);
  expect(
    text({
      query: 'CompletedTotal',
      period: 'ThisMonth',
      count: 12,
      total: 2398.8,
    }),
  ).toEqual(['Pedidos finalizados neste mês: 12', 'Valor total: R$ 2.398,80']);
});

it.each([
  [null, 'Sem dados'],
  [5.03, '5,03 s'],
  [60, '1 min 0 s'],
  [3725.4, '1 h 2 min 5 s'],
])('shows an average of %s seconds as %s', (averageSeconds, shown) => {
  expect(
    text({
      query: 'ApprovalTime',
      period: 'AllTime',
      count: 1,
      averageSeconds,
    }),
  ).toContain(`Tempo médio de aprovação: ${shown}`);
});
