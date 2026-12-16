import type { Page } from '@playwright/test';

import { expectNoViolations } from './axe';
import { API_URL, expect, stubAssistant, test } from './fixtures';

const ANSWER = {
  answer: 'Foram finalizados 12 pedidos neste mês, no total de R$ 2.398,80.',
  data: [
    { query: 'CompletedTotal', period: 'ThisMonth', count: 12, total: 2398.8 },
    { query: 'OrdersByStatus', pending: 1, processing: 2, completed: 12 },
  ],
};

const opener = (page: Page) =>
  page.getByRole('button', { name: 'Perguntar sobre os pedidos' });

const panel = (page: Page) =>
  page.getByRole('complementary', { name: 'Assistente de IA' });
const question = (page: Page) => page.getByLabel('Pergunta', { exact: true });

const WIDE = { width: 1280, height: 800 };
const NARROW = { width: 1279, height: 800 };

async function stubAnswer(page: Page) {
  await page.route(`${API_URL}/assistant/questions`, (route) =>
    route.fulfill({ json: ANSWER }),
  );
}

test('without a key, the page does not mention the assistant', async ({
  page,
  request,
}) => {
  const response = await request.get(`${API_URL}/assistant`);
  const { available } = (await response.json()) as { available: boolean };
  test.skip(available, 'This stack has a key.');

  const checked = page.waitForResponse(`${API_URL}/assistant`);
  await page.goto('/');
  await (await checked).finished();

  await expect(page.getByRole('button', { name: 'Novo pedido' })).toBeVisible();
  await expect(opener(page)).toHaveCount(0);
  await expect(panel(page)).toHaveCount(0);
});

test('when it is turned off, the orders take the whole width', async ({
  page,
  api,
}) => {
  await stubAssistant(page, false);
  await page.setViewportSize({ width: 1440, height: 800 });
  await api.create();
  await page.goto('/');
  await expect(page.getByRole('table')).toBeVisible();

  await expect(opener(page)).toHaveCount(0);
  await expect(panel(page)).toHaveCount(0);
  await expect(
    page.getByRole('button', { name: 'Ir para o assistente' }),
  ).toHaveCount(0);
  const main = await page.getByRole('main').boundingBox();
  expect(main?.width).toBe(
    await page.evaluate(() => document.documentElement.clientWidth),
  );
});

test('in the fixed panel, a question is asked and answered only with the keyboard', async ({
  page,
}) => {
  await stubAssistant(page, true);
  await stubAnswer(page);
  await page.setViewportSize(WIDE);
  await page.goto('/');
  await expect(panel(page)).toBeInViewport({ ratio: 1 });
  await expect(opener(page)).toHaveCount(0);
  await expectNoViolations(page);

  await page.getByRole('button', { name: 'Novo pedido' }).focus();
  await page.keyboard.press('Tab');
  const shortcut = page.getByRole('button', { name: 'Ir para o assistente' });
  await expect(shortcut).toBeFocused();
  await expect(shortcut).toBeInViewport({ ratio: 1 });
  // It disappears during this click, which must still reach the button.
  await page.getByRole('button', { name: 'Novo pedido' }).click();
  await expect(page.getByRole('dialog')).toBeVisible();
  await page.keyboard.press('Escape');
  await page.keyboard.press('Tab');
  await expect(shortcut).toBeFocused();
  await page.keyboard.press('Enter');
  await expect(question(page)).toBeFocused();
  await page.keyboard.type('Qual o valor total de pedidos finalizados?');
  await page.keyboard.press('Enter');

  await expect(page.getByRole('status', { name: 'Resposta' })).toContainText(
    ANSWER.answer,
  );
  await expect(
    page.getByRole('region', { name: 'Dados consultados' }),
  ).toContainText('R$ 2.398,80');
  await expect(question(page)).toHaveValue('');
  await expect(question(page)).toBeFocused();
  await expectNoViolations(page);
});

test('the field of the fixed panel stays in view while the orders scroll', async ({
  page,
  api,
}) => {
  await stubAssistant(page, true);
  await page.setViewportSize({ width: 1280, height: 400 });
  await Promise.all(Array.from({ length: 8 }, () => api.create()));
  await page.goto('/');
  await expect(question(page)).toBeInViewport({ ratio: 1 });
  await page.getByRole('row').last().scrollIntoViewIfNeeded();

  expect(await page.evaluate(() => window.scrollY)).toBeGreaterThan(0);
  await expect(question(page)).toBeInViewport({ ratio: 1 });
});

test('below 1280 px, the button opens a drawer that works only with the keyboard', async ({
  page,
}) => {
  await stubAssistant(page, true);
  await stubAnswer(page);
  await page.setViewportSize(NARROW);
  await page.goto('/');
  await expect(opener(page)).toBeVisible();
  await expect(panel(page)).toHaveCount(0);

  await page.getByRole('button', { name: 'Novo pedido' }).focus();
  await page.keyboard.press('Tab');
  await expect(opener(page)).toBeFocused();
  await page.keyboard.press('Enter');
  const drawer = page.getByRole('dialog', {
    name: 'Perguntar sobre os pedidos',
  });
  await expect(question(page)).toBeFocused();
  for (let presses = 0; presses < 9; presses++) {
    await page.keyboard.press('Tab');
    await expect(drawer.locator(':focus')).toHaveCount(1);
  }
  await expectNoViolations(page);

  await question(page).focus();
  await page.keyboard.type('Quantos?');
  await page.keyboard.press('Enter');
  await expect(drawer.getByText(ANSWER.answer)).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(drawer).toHaveCount(0);
  await expect(opener(page)).toBeFocused();

  await page.keyboard.press('Space');
  await expect(drawer.getByText(ANSWER.answer)).toBeVisible();
  await drawer.getByRole('button', { name: 'Fechar' }).click();
  await expect(opener(page)).toBeFocused();
});

test('the answer is kept when the window crosses 1280 px', async ({ page }) => {
  await stubAssistant(page, true);
  await stubAnswer(page);
  await page.setViewportSize(WIDE);
  await page.goto('/');
  await question(page).fill('Quantos?');
  await question(page).press('Enter');
  await expect(panel(page).getByText(ANSWER.answer)).toBeVisible();

  await page.setViewportSize(NARROW);
  await expect(panel(page)).toHaveCount(0);
  await expect(page.getByRole('dialog')).toHaveCount(0);
  await opener(page).click();
  await expect(page.getByRole('dialog').getByText(ANSWER.answer)).toBeVisible();
});

test('waiting and failing have no WCAG A or AA violations', async ({
  page,
}) => {
  await stubAssistant(page, true);
  const { promise, resolve } = Promise.withResolvers<void>();
  await page.route(`${API_URL}/assistant/questions`, async (route) => {
    await promise;
    await route.fulfill({ status: 502, json: { code: 'assistant_failed' } });
  });
  await page.setViewportSize(WIDE);
  await page.goto('/');
  await question(page).press('Enter');
  await expect(
    page.getByText('A pergunta não pode ficar em branco.'),
  ).toBeVisible();
  await expectNoViolations(page);

  await question(page).fill('Quantos?');
  await question(page).press('Enter');
  await expect(page.getByText('Consultando os pedidos…')).toBeVisible();
  await expectNoViolations(page);

  resolve();
  await expect(panel(page).getByRole('alert')).toBeVisible();
  await expect(question(page)).toHaveValue('Quantos?');
  await expectNoViolations(page);
});

test('the drawer fits in 320 px', async ({ page }) => {
  await stubAssistant(page, true);
  await stubAnswer(page);
  await page.setViewportSize({ width: 320, height: 640 });
  await page.goto('/');
  await opener(page).click();
  await page.getByRole('button', { name: /valor total/ }).click();
  await page.getByRole('button', { name: 'Perguntar', exact: true }).click();
  await page.getByText('Dados consultados').scrollIntoViewIfNeeded();

  const drawer = page.getByRole('dialog');
  await expect(drawer).toBeInViewport({ ratio: 1 });
  await expect(question(page)).toBeInViewport({ ratio: 1 });
  const overflowing = await drawer.evaluate((element) =>
    [element, ...element.querySelectorAll('div, section')]
      .filter((part) => part.scrollWidth > part.clientWidth)
      .map((part) => part.className),
  );
  expect(overflowing).toEqual([]);
});

test('in a low window, the answer comes into view', async ({ page }) => {
  await stubAssistant(page, true);
  await stubAnswer(page);
  await page.setViewportSize({ width: 1280, height: 400 });
  await page.goto('/');
  await page.getByRole('button', { name: /valor total/ }).click();
  await page.keyboard.press('Enter');

  await expect(panel(page).getByText(ANSWER.answer)).toBeInViewport();
});
