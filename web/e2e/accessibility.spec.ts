import AxeBuilder from '@axe-core/playwright';
import type { Locator, Page } from '@playwright/test';

import { expect, test, uniqueName } from './fixtures';

const WCAG_A_AA = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'];

async function expectNoViolations(page: Page) {
  const { violations } = await new AxeBuilder({ page })
    .withTags(WCAG_A_AA)
    .analyze();

  expect(
    violations.map(({ id, nodes }) => ({
      id,
      targets: nodes.map((node) => node.target),
    })),
  ).toEqual([]);
}

test('the list and the form have no WCAG A or AA violations', async ({
  page,
  context,
  api,
}) => {
  const order = await api.create();
  await page.goto('/');
  await expect(
    page.getByRole('row').filter({ hasText: order.customer }),
  ).toBeVisible();
  await expectNoViolations(page);

  await page.getByRole('button', { name: 'Novo pedido' }).click();
  await expect(page.getByRole('dialog')).toBeVisible();
  await expectNoViolations(page);

  await page.getByRole('button', { name: 'Criar pedido' }).click();
  await expect(page.getByText('Informe o valor.')).toBeVisible();
  await expectNoViolations(page);

  await page.getByRole('button', { name: 'Cancelar' }).click();
  await context.setOffline(true);
  await expect(page.getByText('podem estar desatualizados')).toBeVisible();
  await expectNoViolations(page);
});

test('the details have no WCAG A or AA violations', async ({ page, api }) => {
  const order = await api.create();
  await page.goto(`/orders/${order.id}`);
  await expect(page.getByText(order.id, { exact: true })).toBeVisible();
  await expectNoViolations(page);
});

for (const [description, id] of [
  ['an unknown order', '0193c8f2-7a1e-7c3b-9d54-000000000000'],
  ['an id that is not a UUID', 'abc'],
] as const) {
  test(`${description} is shown as not found, without violations`, async ({
    page,
  }) => {
    await page.goto(`/orders/${id}`);
    await expect(
      page.getByRole('heading', { name: 'Pedido não encontrado' }),
    ).toBeVisible();
    await expectNoViolations(page);

    await page.getByRole('link', { name: 'Ver todos os pedidos' }).click();
    await expect(page.getByRole('heading', { name: 'Pedidos' })).toBeVisible();
  });
}

test('an order can be created and opened only with the keyboard', async ({
  page,
}) => {
  const customer = uniqueName('Teclado');
  const newOrder = page.getByRole('button', { name: 'Novo pedido' });

  async function tabTo(target: Locator) {
    await page.keyboard.press('Tab');
    await expect(target).toBeFocused();
    await expect(target).toHaveCSS('outline-style', 'solid');
  }

  await page.goto('/');
  await tabTo(page.getByRole('link', { name: 'OrderFlow' }));
  await tabTo(page.getByRole('link', { name: 'Documentação da API' }));
  await tabTo(newOrder);
  await page.keyboard.press('Enter');
  await expect(page.getByLabel('Cliente')).toBeFocused();
  await page.keyboard.press('Escape');
  await expect(newOrder).toBeFocused();

  await page.keyboard.press('Enter');
  await expect(page.getByLabel('Cliente')).toBeFocused();
  await page.keyboard.type(customer);
  await tabTo(page.getByLabel('Produto'));
  await page.keyboard.type('Mouse');
  await tabTo(page.getByLabel('Valor (R$)'));
  await page.keyboard.type('50');
  await page.keyboard.press('Enter');

  await expect(
    page.getByText(`Pedido de ${customer} criado, no valor de R$ 50,00.`),
  ).toBeVisible();
  await expect(newOrder).toBeFocused();
  await tabTo(page.getByRole('link', { name: 'Ver pedido', exact: true }));
  await page.keyboard.press('Enter');
  await expect(
    page.getByRole('heading', { name: 'Detalhe do pedido' }),
  ).toBeVisible();
  await expect(page.getByText(customer, { exact: true })).toBeVisible();
});
