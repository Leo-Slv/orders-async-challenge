import { randomUUID } from 'node:crypto';

import {
  test as base,
  type APIRequestContext,
  expect,
  type Page,
  type WebSocketRoute,
} from '@playwright/test';
import type { z } from 'zod';

import {
  orderDetailsSchema,
  orderSchema,
} from '../src/features/orders/schemas/order';
import { orderStatusChangedSchema } from '../src/features/orders/schemas/order-status-changed';

export const API_URL = process.env.E2E_API_URL ?? 'http://localhost:8080';
export const HUB_URL = `${API_URL.replace(/^http/, 'ws')}/hubs/orders`;

/** How long an order may take to be completed: 5 seconds of processing, plus the queue of a busy stack. */
export const COMPLETION_TIMEOUT_MS = 45_000;

/** The next polling cycle or connection attempt comes within 10 seconds, and a busy stack takes a while to answer it. */
export const RECOVERY_TIMEOUT_MS = 25_000;

interface NewOrder {
  customer: string;
  product: string;
  amount: number;
}

/** Orders are created and read in the real API, without the page. */
export class OrdersApi {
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

/** Only the assistant is replaced: a real answer would need a key, cost money and never be the same. */
export async function stubAssistant(page: Page, available: boolean) {
  await page.route(`${API_URL}/assistant`, (route) =>
    route.fulfill({ json: { available } }),
  );
}

/** Every test finds its own orders by name, so it does not depend on what the database already has. */
export function uniqueName(prefix: string): string {
  return `${prefix} ${randomUUID().slice(0, 8)}`;
}

/** Stands between the page and the hub, so that a test can cut the real connection and bring it back. */
class HubControl {
  accepted = 0;
  private blocked = false;
  private readonly forwarded: Notices = [];
  private isForwarded: (orderId: string) => boolean = () => true;
  private readonly open = new Set<[WebSocketRoute, WebSocketRoute]>();

  handle(socket: WebSocketRoute) {
    if (this.blocked) {
      void socket.close();
      return;
    }

    this.accepted++;
    const server = socket.connectToServer();
    this.open.add([socket, server]);
    server.onMessage((message) => {
      // One frame may bring the notices of several orders, so each one is judged by itself.
      const records = splitRecords(message).filter((record) =>
        readNotices(record).every(({ orderId }) => this.isForwarded(orderId)),
      );
      if (records.length > 0) {
        const allowed = records.join('');
        this.forwarded.push(...readNotices(allowed));
        socket.send(allowed);
      }
    });
  }

  /** Cuts the connection, and refuses new ones until it is restored. */
  async drop() {
    this.blocked = true;
    const sockets = [...this.open];
    this.open.clear();
    await Promise.all(
      sockets.map(async ([page, server]) => {
        // In this order, what the page had already sent still finds the other side open.
        await page.close();
        await server.close();
      }),
    );
  }

  restore() {
    this.blocked = false;
  }

  /** The connection stays open, but the page is only told about these orders, not those of other tests. */
  forwardOnly(...orderIds: string[]) {
    this.isForwarded = (orderId) => orderIds.includes(orderId);
  }

  versionsOf(orderId: string) {
    return this.forwarded
      .filter((notice) => notice.orderId === orderId)
      .map((notice) => notice.version);
  }
}

/** SignalR ends each message with this character, and may send several at once. */
const RECORD_SEPARATOR = '\u001e';

type Notices = z.infer<typeof orderStatusChangedSchema>[];

/** Each one keeps its separator. */
function splitRecords(payload: string | Buffer): string[] {
  return payload
    .toString()
    .split(RECORD_SEPARATOR)
    .filter(Boolean)
    .map((record) => record + RECORD_SEPARATOR);
}

function readNotices(payload: string | Buffer): Notices {
  return splitRecords(payload)
    .map((record) => JSON.parse(record.slice(0, -RECORD_SEPARATOR.length)))
    .filter((record) => record.target === 'OrderStatusChanged')
    .map((record) => orderStatusChangedSchema.parse(record.arguments[0]));
}

/** The messages the page receives from now on, read from the real connection. */
export function noticesIn(page: Page) {
  const notices: Notices = [];
  page.on('websocket', (socket) => {
    if (socket.url() === HUB_URL) {
      socket.on('framereceived', ({ payload }) =>
        notices.push(...readNotices(payload)),
      );
    }
  });

  return notices;
}

export const test = base.extend<{
  api: OrdersApi;
  hub: HubControl;
  pageErrors: void;
}>({
  api: async ({ request }, provide) => {
    await provide(new OrdersApi(request));
  },
  // Only for the tests that ask for it. In the others, the page connects directly.
  hub: async ({ page }, provide) => {
    const hub = new HubControl();
    await page.routeWebSocket(HUB_URL, (socket) => hub.handle(socket));
    await provide(hub);
  },
  // Applies to every test: hydration and other unexpected errors only show up in the console.
  pageErrors: [
    async ({ page }, provide) => {
      const errors: string[] = [];
      page.on('pageerror', (error) => errors.push(String(error)));
      page.on('console', (message) => {
        // The browser logs each failed request or connection, which some tests cause on purpose.
        if (
          message.type() === 'error' &&
          !message.text().startsWith('Failed to load resource') &&
          !message.text().startsWith(`WebSocket connection to '${HUB_URL}'`)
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
