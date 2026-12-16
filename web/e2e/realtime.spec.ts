import type { Locator, Page } from '@playwright/test';

import {
  API_URL,
  COMPLETION_TIMEOUT_MS,
  expect,
  HUB_URL,
  noticesIn,
  RECOVERY_TIMEOUT_MS,
  test,
  uniqueName,
} from './fixtures';

const ACTIVE = 'Atualização em tempo real ativa.';
const UNAVAILABLE =
  'Tempo real indisponível. Os dados são consultados periodicamente.';

const indicatorOf = (page: Page) =>
  page.getByRole('status', { name: 'Atualização' });
const rowOf = (page: Page, customer: string) =>
  page.getByRole('row').filter({ hasText: customer });

/** Counts the readings of one address, and when the last one was made. */
function watchReadings(page: Page, path: string) {
  const readings = { count: 0, lastAt: 0 };
  page.on('request', (request) => {
    if (request.method() === 'GET' && request.url() === `${API_URL}${path}`) {
      readings.count++;
      readings.lastAt = Date.now();
    }
  });

  return readings;
}

function countLoads(page: Page) {
  const loads = { count: 0 };
  page.on('load', () => loads.count++);

  return loads;
}

async function createInForm(page: Page) {
  const customer = uniqueName('Tempo real');
  await page.getByRole('button', { name: 'Novo pedido' }).click();
  await page.getByLabel('Cliente').fill(customer);
  await page.getByLabel('Produto').fill('Teclado');
  await page.getByLabel('Valor (R$)').fill('199,9');
  await page.getByRole('button', { name: 'Criar pedido' }).click();
  await expect(rowOf(page, customer)).toBeVisible();

  return customer;
}

/** Opens the order without loading the page again, which keeps the connection. */
async function openCreated(page: Page) {
  await page.getByRole('link', { name: 'Ver pedido', exact: true }).click();
  await expect(
    page.getByRole('heading', { name: 'Detalhe do pedido' }),
  ).toBeVisible();

  return new URL(page.url()).pathname.split('/').at(-1) ?? '';
}

const currentStep = (page: Page) =>
  page.getByRole('main').locator('[aria-current="step"]');

async function expectStatus(place: Locator, status: string) {
  await expect(place).toContainText(status, { timeout: COMPLETION_TIMEOUT_MS });
}

test.describe('with the real-time connection', () => {
  test('the list follows an order by the messages, without polling', async ({
    page,
    hub,
  }) => {
    const readings = watchReadings(page, '/orders');
    const loads = countLoads(page);
    await page.goto('/');
    await expect(indicatorOf(page)).toHaveText(ACTIVE);

    const row = rowOf(page, await createInForm(page));
    const address = await row.getByRole('link').getAttribute('href');
    const id = address?.split('/').at(-1) ?? '';
    // The list would also be read again for the orders of other tests.
    hub.forwardOnly(id);
    await expectStatus(row, 'Processando');
    readings.count = 0;
    await expectStatus(row, 'Finalizado');

    // Processing lasts 5 seconds: polling every 2 seconds would read the list at least twice.
    expect(readings.count).toBe(1);
    expect(hub.versionsOf(id)).toEqual([2, 3]);
    await expect(indicatorOf(page)).toHaveText(ACTIVE);
    expect(loads.count).toBe(1);
  });

  test('the details follow an order by the messages, without polling', async ({
    page,
  }) => {
    const notices = noticesIn(page);
    const loads = countLoads(page);
    await page.goto('/');
    await expect(indicatorOf(page)).toHaveText(ACTIVE);
    await createInForm(page);
    const id = await openCreated(page);
    const readings = watchReadings(page, `/orders/${id}`);

    await expectStatus(currentStep(page), 'Processando');
    await expect(indicatorOf(page)).toHaveText(ACTIVE);
    readings.count = 0;
    await expectStatus(currentStep(page), 'Finalizado');

    // Processing lasts 5 seconds: polling every 2 seconds would read the order at least twice.
    expect(readings.count).toBe(1);
    expect(
      notices.filter((notice) => notice.orderId === id).map((n) => n.version),
    ).toEqual([2, 3]);
    expect(loads.count).toBe(1);
  });
});

test.describe('without the real-time connection', () => {
  test.beforeEach(({ hub }) => hub.drop());

  test('the list follows an order by polling', async ({ page, hub }) => {
    const loads = countLoads(page);
    await page.goto('/');
    await expect(indicatorOf(page)).toHaveText(UNAVAILABLE);

    const row = rowOf(page, await createInForm(page));
    await expectStatus(row, 'Processando');
    await expectStatus(row, 'Finalizado');

    await expect(indicatorOf(page)).toHaveText(UNAVAILABLE);
    expect(hub.accepted).toBe(0);
    expect(loads.count).toBe(1);
  });

  test('the details follow an order by polling', async ({ page, hub, api }) => {
    const loads = countLoads(page);
    const order = await api.create();
    await page.goto(`/orders/${order.id}`);
    await expect(indicatorOf(page)).toHaveText(UNAVAILABLE);

    await expectStatus(currentStep(page), 'Processando');
    await expectStatus(currentStep(page), 'Finalizado');

    expect(hub.accepted).toBe(0);
    expect(loads.count).toBe(1);
  });
});

test('polling takes over when the connection is lost, and stops when it is back', async ({
  page,
  hub,
  api,
}) => {
  const readings = watchReadings(page, '/orders');
  const loads = countLoads(page);
  await page.goto('/');
  await expect(indicatorOf(page)).toHaveText(ACTIVE);
  const row = rowOf(page, await createInForm(page));
  await expectStatus(row, 'Processando');

  await hub.drop();
  await expect(indicatorOf(page)).toHaveText(UNAVAILABLE);
  const beforePolling = readings.count;
  await expectStatus(row, 'Finalizado');
  await expect.poll(() => readings.count).toBeGreaterThan(beforePolling + 1);
  await expect(indicatorOf(page)).toHaveText(UNAVAILABLE);

  hub.restore();
  await expect(indicatorOf(page)).toHaveText(ACTIVE, {
    timeout: RECOVERY_TIMEOUT_MS,
  });
  const other = await api.create();
  await expectStatus(rowOf(page, other.customer), 'Finalizado');
  await expect(indicatorOf(page)).toHaveText(ACTIVE);

  // Other tests also create orders. Without their messages, only polling would read the list again, at
  // most 10 seconds after the last time; the check of the open connection takes 30.
  hub.forwardOnly();
  await expect
    .poll(() => Date.now() - readings.lastAt, { timeout: 40_000 })
    .toBeGreaterThan(12_000);
  expect(loads.count).toBe(1);
});

test('the same connection serves the list and the details', async ({
  page,
  api,
}) => {
  const order = await api.create();
  const sockets: { isClosed: () => boolean }[] = [];
  page.on('websocket', (socket) => {
    if (socket.url() === HUB_URL) {
      sockets.push(socket);
    }
  });
  await page.goto('/');
  await expect(indicatorOf(page)).toHaveText(ACTIVE);

  for (let visit = 0; visit < 2; visit++) {
    await rowOf(page, order.customer)
      .getByRole('link', { name: /^Ver pedido/ })
      .click();
    await expect(page.getByText(order.id, { exact: true })).toBeVisible();
    await page.getByRole('link', { name: 'Todos os pedidos' }).click();
    await expect(rowOf(page, order.customer)).toBeVisible();
  }

  await expect(indicatorOf(page)).toHaveText(ACTIVE);
  expect(sockets.map((socket) => socket.isClosed())).toEqual([false]);
});
