import type { Page } from '@playwright/test';

import {
  API_URL,
  COMPLETION_TIMEOUT_MS,
  expect,
  isHub,
  test,
  uniqueName,
} from './fixtures';

// The only tests that wait for a real token to expire. They need an API that was started with
// JWT_LIFETIME_MINUTES=1, and this variable says that it was.
test.skip(
  process.env.E2E_SHORT_TOKENS !== 'true',
  'The tokens of this stack last too long.',
);
test.setTimeout(240_000);

const EXPIRATION_TIMEOUT_MS = 90_000;
const ACTIVE = 'Atualização em tempo real ativa.';

const indicatorOf = (page: Page) =>
  page.getByRole('status', { name: 'Atualização' });

/** Everything that would show that the user noticed the renewal. */
function watch(page: Page) {
  const seen = { loads: 0, refreshes: 0, refused: 0, addresses: new Set() };
  page.on('load', () => seen.loads++);
  page.on('framenavigated', (frame) =>
    seen.addresses.add(new URL(frame.url()).pathname),
  );
  page.on('response', (response) => {
    if (response.url() === `${API_URL}/auth/refresh`) {
      seen.refreshes++;
    } else if (response.status() === 401) {
      seen.refused++;
    }
  });

  return seen;
}

async function createAndFollow(page: Page) {
  const customer = uniqueName('Depois de expirar');
  await page.getByRole('button', { name: 'Novo pedido' }).click();
  await page.getByLabel('Cliente').fill(customer);
  await page.getByLabel('Produto').fill('Teclado');
  await page.getByLabel('Valor (R$)').fill('199,9');
  await page.getByRole('button', { name: 'Criar pedido' }).click();
  await expect(
    page.getByRole('row').filter({ hasText: customer }).getByText('Finalizado'),
  ).toBeVisible({ timeout: COMPLETION_TIMEOUT_MS });
}

test('the real-time connection is replaced when its token expires, unnoticed', async ({
  page,
}) => {
  const seen = watch(page);
  const sockets: { isClosed: () => boolean }[] = [];
  page.on('websocket', (socket) => {
    if (isHub(socket.url())) {
      sockets.push(socket);
    }
  });
  await page.goto('/');
  await expect(indicatorOf(page)).toHaveText(ACTIVE);
  await indicatorOf(page).evaluate((region) => {
    const texts: string[] = [];
    Object.assign(window, { indicatorTexts: texts });
    new MutationObserver(() => texts.push(region.textContent ?? '')).observe(
      region,
      { childList: true, characterData: true, subtree: true },
    );
  });

  await expect
    .poll(() => sockets.map((socket) => socket.isClosed()), {
      timeout: EXPIRATION_TIMEOUT_MS,
    })
    .toEqual([true, false]);
  await createAndFollow(page);

  expect(
    await page.evaluate(
      () => (window as unknown as { indicatorTexts: string[] }).indicatorTexts,
    ),
  ).not.toContainEqual(expect.stringContaining('indisponível'));
  expect(seen.refreshes).toBeGreaterThanOrEqual(2);
  expect(seen.loads).toBe(1);
  expect([...seen.addresses]).toEqual(['/']);
});

test('polling goes on after the token expires, without the real-time connection', async ({
  page,
  hub,
}) => {
  await hub.drop();
  const seen = watch(page);
  await page.goto('/');
  await expect(indicatorOf(page)).toContainText('Tempo real indisponível');

  await expect
    .poll(() => seen.refreshes, { timeout: EXPIRATION_TIMEOUT_MS })
    .toBeGreaterThanOrEqual(2);
  await createAndFollow(page);

  expect(seen.loads).toBe(1);
  expect([...seen.addresses]).toEqual(['/']);
});
