import { useState } from 'react';

import { findStatusChanges, type TrackedOrder } from '../lib/status';

interface StatusChanges {
  changes: readonly TrackedOrder[];
  /**
   * Every order that changed since the first load. Its highlight plays only once for each version, and
   * must not be cut short by the next update, which may come right after with the change of another order.
   */
  changedIds: ReadonlySet<string>;
  /** Identifies the update, so that two equal messages are still announced twice. */
  update: number;
}

/**
 * Compares each update with the previous one; the first load has nothing to be compared with. TanStack
 * Query keeps the reference of data that did not change, so a new reference means a real update.
 */
export function useStatusChanges(
  orders: readonly TrackedOrder[] | undefined,
): StatusChanges {
  const [state, setState] = useState<StatusChanges & { orders: typeof orders }>(
    { orders, changes: [], changedIds: new Set(), update: 0 },
  );

  if (orders === state.orders) {
    return state;
  }

  const changes =
    orders && state.orders ? findStatusChanges(state.orders, orders) : [];
  const next = {
    orders,
    changes,
    changedIds: new Set([
      ...state.changedIds,
      ...changes.map((order) => order.id),
    ]),
    update: state.update + 1,
  };
  // React runs the component again before showing anything.
  setState(next);

  return next;
}
