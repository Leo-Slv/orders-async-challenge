import { randomUUID } from 'node:crypto';

import { test as base, type APIRequestContext, expect } from '@playwright/test';

import {
  orderDetailsSchema,
  orderSchema,
} from '../src/features/orders/schemas/order';

export const API_URL = process.env.E2E_API_URL ?? 'http://localhost:8080';

/** How long an order may take to be completed: 5 seconds of processing, plus the queue of a busy stack. */
export const COMPLETION_TIMEOUT_MS = 45_000;

/** The next polling cycle comes within 10 seconds, and a busy stack takes a while to answer it. */
export const RECOVERY_TIMEOUT_MS = 25_000;

interface NewOrder {
  customer: string;
  product: string;
  amount: number;
}

/** Orders are created and read in the real API, without the page. */
class OrdersApi {
  constructor(private readonly request: APIRequestContext) {}

  async create(order: Partial<NewOrder> = {}) {
    const response = await this.request.post(`${API_URL}/orders`, {
      data: {
        customer: uniqueName('Cliente'),
        product: 'Teclado',
        amount: 199.9,
        ...order,
      },
    });
    expect(response.status()).toBe(201);

    return orderSchema.parse(await response.json());
  }

  async get(id: string) {
    const response = await this.request.get(`${API_URL}/orders/${id}`);
    expect(response.status()).toBe(200);

    return orderDetailsSchema.parse(await response.json());
  }

  async listText() {
    return (await this.request.get(`${API_URL}/orders`)).text();
  }
}

/** Every test finds its own orders by name, so it does not depend on what the database already has. */
export function uniqueName(prefix: string): string {
  return `${prefix} ${randomUUID().slice(0, 8)}`;
}

export const test = base.extend<{ api: OrdersApi; pageErrors: void }>({
  api: async ({ request }, provide) => {
    await provide(new OrdersApi(request));
  },
  // Applies to every test: hydration and other unexpected errors only show up in the console.
  pageErrors: [
    async ({ page }, provide) => {
      const errors: string[] = [];
      page.on('pageerror', (error) => errors.push(String(error)));
      page.on('console', (message) => {
        // The browser logs each failed request, which some tests cause on purpose.
        if (
          message.type() === 'error' &&
          !message.text().startsWith('Failed to load resource')
        ) {
          errors.push(message.text());
        }
      });

      await provide();

      expect(errors).toEqual([]);
    },
    { auto: true },
  ],
});

export { expect };
