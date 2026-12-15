import { z } from 'zod';

/** What the hub sends. It only says what to read again: the status comes from the HTTP API. */
export const orderStatusChangedSchema = z.object({
  orderId: z.uuid(),
  version: z.int().min(1),
});
