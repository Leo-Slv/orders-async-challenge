import { describe, expect, it } from 'vitest';

import { readGolden } from '@/test/goldens';
import { buildOrderDetails } from '@/test/orders';

import { orderDetailsSchema, orderListSchema, orderSchema } from './order';

describe('order contracts', () => {
  it.each([
    ['Order_created', orderSchema],
    ['Order_list', orderListSchema],
    ['Order_details', orderDetailsSchema],
  ])('reads the whole %s response of the API', (golden, schema) => {
    const response = readGolden(golden);

    // Equal, so no field of the response is left out of the schema.
    expect(schema.parse(response)).toEqual(response);
  });

  it('ignores new fields', () => {
    const order = buildOrderDetails();

    expect(orderDetailsSchema.parse({ ...order, discount: 10 })).toEqual(order);
  });

  it.each([
    ['an unknown status', { status: 'Cancelled' }],
    ['a missing field', { customer: undefined }],
    ['an amount as text', { amount: '199.90' }],
    ['a date that is not UTC', { createdAt: '2026-12-15T10:45:30-03:00' }],
    ['an empty history', { history: [] }],
  ])('refuses %s', (_, change) => {
    const response = { ...buildOrderDetails(), ...change };

    expect(orderDetailsSchema.safeParse(response).success).toBe(false);
  });
});
