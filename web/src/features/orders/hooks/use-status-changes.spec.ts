import { renderHook } from '@testing-library/react';
import { expect, it } from 'vitest';

import { buildOrder, OTHER_ORDER_ID } from '@/test/orders';

import type { TrackedOrder } from '../lib/status';
import { useStatusChanges } from './use-status-changes';

function track(first?: TrackedOrder[]) {
  return renderHook(
    ({ orders }: { orders: TrackedOrder[] | undefined }) =>
      useStatusChanges(orders),
    { initialProps: { orders: first } },
  );
}

it('finds nothing in the first load', () => {
  const { result, rerender } = track();
  rerender({ orders: [buildOrder({ status: 'Processing' })] });

  expect(result.current.changes).toEqual([]);
});

it('finds only the orders whose version grew', () => {
  const other = buildOrder({ id: OTHER_ORDER_ID });
  const { result, rerender } = track([buildOrder(), other]);
  const changed = buildOrder({ status: 'Processing' });
  rerender({ orders: [changed, other] });

  expect(result.current.changes).toEqual([changed]);
});

it('ignores a new order and an older version', () => {
  const { result, rerender } = track([buildOrder({ status: 'Completed' })]);
  rerender({
    orders: [
      buildOrder({ id: OTHER_ORDER_ID }),
      buildOrder({ status: 'Processing' }),
    ],
  });

  expect(result.current.changes).toEqual([]);
});

it('identifies each update, and keeps the result while there is none', () => {
  const { result, rerender } = track([buildOrder()]);
  const processing = [buildOrder({ status: 'Processing' })];
  rerender({ orders: processing });
  const afterFirst = result.current;

  rerender({ orders: processing });
  expect(result.current).toEqual(afterFirst);

  rerender({ orders: [buildOrder({ status: 'Completed' })] });
  expect(result.current.update).not.toBe(afterFirst.update);
  expect(result.current.changes).toHaveLength(1);
});
