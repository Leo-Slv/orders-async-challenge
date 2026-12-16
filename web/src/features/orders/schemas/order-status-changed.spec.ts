import { describe, expect, it } from 'vitest';

import { readGolden } from '@/test/goldens';

import { orderStatusChangedSchema } from './order-status-changed';

describe('orderStatusChangedSchema', () => {
  it('accepts the notification that the API really sends', () => {
    const notification = readGolden('Order_status_notification');

    expect(orderStatusChangedSchema.parse(notification)).toEqual(notification);
  });

  it.each([
    ['an id that is not a UUID', { orderId: '1', version: 2 }],
    ['no version', { orderId: '0193c8f2-7a1e-7c3b-9d54-000000000001' }],
  ])('refuses %s', (_, notification) => {
    expect(orderStatusChangedSchema.safeParse(notification).success).toBe(
      false,
    );
  });
});
