import type { Page } from '@playwright/test';

import { expectNoViolations } from './axe';
import { API_URL, expect, test } from './fixtures';

const ANSWER = {
  answer: 'Foram finalizados 12 pedidos neste mês, no total de R$ 2.398,80.',
  data: [
    { query: 'CompletedTotal', period: 'ThisMonth', count: 12, total: 2398.8 },
    { query: 'OrdersByStatus', pending: 1, processing: 2, completed: 12 },
  ],
};

const opener = (page: Page) =>
  page.getByRole('button', { name: 'Perguntar sobre os pedidos' });

/** Only the assistant is replaced: a real answer would need a key, cost money and never be the same. */
async function stubAssistant(page: Page) {
  await page.route(`${API_URL}/assistant`, (route) =>
    route.fulfill({ json: { available: true } }),
  );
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
});

test('a question is asked and answered only with the keyboard', async ({
  page,
}) => {
  await stubAssistant(page);
  await page.goto('/');
  await opener(page).focus();
  await page.keyboard.press('Enter');
  await expect(page.getByLabel('Pergunta', { exact: true })).toBeFocused();
  await expectNoViolations(page);

  await page.keyboard.type('Qual o valor total de pedidos finalizados?');
  await page.keyboard.press('Enter');

  await expect(page.getByRole('status', { name: 'Resposta' })).toContainText(
    ANSWER.answer,
  );
  await expect(
    page.getByRole('region', { name: 'Dados consultados' }),
  ).toContainText('R$ 2.398,80');
  await expectNoViolations(page);

  await page.keyboard.press('Escape');
  await expect(opener(page)).toBeFocused();
});

test('the dialog fits in 320 px', async ({ page }) => {
  await stubAssistant(page);
  await page.setViewportSize({ width: 320, height: 640 });
  await page.goto('/');
  await opener(page).click();
  await page.getByRole('button', { name: /valor total/ }).click();
  await page.getByRole('button', { name: 'Perguntar', exact: true }).click();
  await page.getByText('Dados consultados').scrollIntoViewIfNeeded();

  const overflow = await page
    .getByRole('dialog')
    .evaluate((dialog) => dialog.scrollWidth - dialog.clientWidth);
  expect(overflow).toBeLessThanOrEqual(0);
  expect(
    await page.evaluate(
      () =>
        document.documentElement.scrollWidth -
        document.documentElement.clientWidth,
    ),
  ).toBeLessThanOrEqual(0);
});
