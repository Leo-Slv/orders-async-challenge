import { apiGet, apiPost } from '@/lib/http/api-client';

import type { CreateOrderRequest } from '../schemas/create-order';
import {
  orderDetailsSchema,
  orderListSchema,
  orderSchema,
} from '../schemas/order';

export function listOrders(signal?: AbortSignal) {
  return apiGet('/orders', { schema: orderListSchema, signal });
}

export function getOrder(id: string, signal?: AbortSignal) {
  return apiGet(`/orders/${encodeURIComponent(id)}`, {
    schema: orderDetailsSchema,
    signal,
  });
}

export function createOrder(order: CreateOrderRequest) {
  return apiPost('/orders', order, { schema: orderSchema });
}
