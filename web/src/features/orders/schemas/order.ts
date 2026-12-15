import { z } from 'zod';

/** In the only sequence the API allows. */
export const ORDER_STATUSES = ['Pending', 'Processing', 'Completed'] as const;

const orderStatusSchema = z.enum(ORDER_STATUSES);

export const orderSchema = z.object({
  id: z.uuid(),
  customer: z.string(),
  product: z.string(),
  amount: z.number(),
  status: orderStatusSchema,
  createdAt: z.iso.datetime(),
  version: z.int().min(1),
});

export const orderListSchema = z.array(orderSchema);

export const orderDetailsSchema = orderSchema.extend({
  history: z
    .array(
      z.object({ status: orderStatusSchema, occurredAt: z.iso.datetime() }),
    )
    .min(1),
});
