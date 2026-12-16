import { z } from 'zod';

const periodSchema = z.enum(['Today', 'ThisMonth', 'AllTime']);
const countSchema = z.int().min(0);

const queryResultSchema = z.discriminatedUnion('query', [
  z.object({
    query: z.literal('CreatedOrders'),
    period: periodSchema,
    count: countSchema,
  }),
  z.object({
    query: z.literal('OrdersByStatus'),
    pending: countSchema,
    processing: countSchema,
    completed: countSchema,
  }),
  z.object({
    query: z.literal('ApprovalTime'),
    period: periodSchema,
    count: countSchema,
    averageSeconds: z.number().nullable(),
  }),
  z.object({
    query: z.literal('CompletedTotal'),
    period: periodSchema,
    count: countSchema,
    total: z.number(),
  }),
]);

export const assistantSchema = z.object({ available: z.boolean() });

export const answerSchema = z.object({
  answer: z.string(),
  data: z.array(queryResultSchema),
});
