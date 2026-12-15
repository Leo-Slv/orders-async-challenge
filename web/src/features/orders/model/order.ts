import type { z } from 'zod';

import type { orderDetailsSchema, orderSchema } from '../schemas/order';

export type Order = z.infer<typeof orderSchema>;
export type OrderDetails = z.infer<typeof orderDetailsSchema>;
export type OrderStatus = Order['status'];
