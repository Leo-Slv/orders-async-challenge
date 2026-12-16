import { COMPLETION_TIMEOUT_MS, expect, test, uniqueName } from './fixtures';

const formatter = new Intl.DateTimeFormat('pt-BR', {
  dateStyle: 'short',
  timeStyle: 'medium',
  timeZone: 'America/Sao_Paulo',
});

test('an order created in the form is completed without reloading the page', async ({
  page,
  api,
}) => {
  let loads = 0;
  page.on('load', () => loads++);
  const customer = uniqueName('Maria Silva');

  await page.goto('/');
  await page.getByRole('button', { name: 'Novo pedido' }).click();
  await page.getByLabel('Cliente').fill(customer);
  await page.getByLabel('Produto').fill('Teclado mecânico');
  await page.getByLabel('Valor (R$)').fill('1.234,5');
  await page.getByRole('button', { name: 'Criar pedido' }).click();

  await expect(
    page.getByText(`Pedido de ${customer} criado, no valor de R$ 1.234,50.`),
  ).toBeVisible();
  const row = page.getByRole('row').filter({ hasText: customer });
  await expect(row).toBeVisible();
  await expect(row.getByText('Finalizado')).toBeVisible({
    timeout: COMPLETION_TIMEOUT_MS,
  });

  await row.getByRole('link', { name: /^Ver pedido/ }).click();
  await expect(
    page.getByRole('heading', { name: 'Detalhe do pedido' }),
  ).toBeVisible();
  expect(loads).toBe(1);

  const id = new URL(page.url()).pathname.split('/').at(-1) ?? '';
  const order = await api.get(id);
  expect(order).toMatchObject({
    customer,
    product: 'Teclado mecânico',
    amount: 1234.5,
    status: 'Completed',
  });
  expect(order.history.map((change) => change.status)).toEqual([
    'Pending',
    'Processing',
    'Completed',
  ]);

  async function expectDetails() {
    const main = page.getByRole('main');
    await expect(main.getByText(id, { exact: true })).toBeVisible();
    await expect(main.getByText(customer, { exact: true })).toBeVisible();
    await expect(main.getByText('Teclado mecânico')).toBeVisible();
    await expect(main.getByText(/^R\$\s1\.234,50$/)).toBeVisible();

    const steps = main.getByRole('listitem');
    await expect(steps).toHaveCount(3);
    for (const [index, label] of [
      'Pendente',
      'Processando',
      'Finalizado',
    ].entries()) {
      const occurredAt = order.history[index]?.occurredAt ?? '';
      const step = steps.nth(index);
      await expect(step).toContainText(label);
      await expect(step.locator('time')).toHaveAttribute(
        'datetime',
        occurredAt,
      );
      await expect(step.locator('time')).toHaveText(
        formatter.format(new Date(occurredAt)),
      );
    }
  }

  await expectDetails();
  await page.goto(`/orders/${id}`);
  await expectDetails();
});

test('the details follow an order until it is completed, and then stop polling', async ({
  page,
  api,
}) => {
  const order = await api.create();
  await page.goto(`/orders/${order.id}`);

  await expect(page.getByText('Ainda não ocorreu')).not.toHaveCount(0);
  await expect(
    page.getByText('Pedido finalizado, sem novas atualizações.'),
  ).toBeVisible({ timeout: COMPLETION_TIMEOUT_MS });
  await expect(page.getByText('Ainda não ocorreu')).toHaveCount(0);
  await expect(
    page.getByRole('status', { name: 'Mudanças de status' }),
  ).toHaveText(`Pedido de ${order.customer}: Finalizado`);

  // Visible, but not announced: the status change already says it.
  await expect(page.getByRole('status', { name: 'Atualização' })).toHaveText(
    '',
  );

  // Longer than two polling cycles of an order in progress.
  await expect(
    page.waitForRequest((request) => request.resourceType() === 'fetch', {
      timeout: 5_000,
    }),
  ).rejects.toThrow('Timeout');
});

for (const [reducedMotion, animation] of [
  ['no-preference', /^status-changed-(odd|even)$/],
  ['reduce', 'none'],
] as const) {
  test(`a status change is highlighted with reduced motion set to ${reducedMotion}`, async ({
    page,
    api,
  }) => {
    await page.emulateMedia({ reducedMotion });
    await page.goto('/');
    // Open before the order exists: what was completed before the first load is never highlighted.
    await expect(page.getByRole('status', { name: 'Atualização' })).toHaveText(
      'Atualização em tempo real ativa.',
    );
    const order = await api.create();

    const row = page.getByRole('row').filter({ hasText: order.customer });
    await expect(row).toHaveAttribute('data-highlight', /odd|even/, {
      timeout: COMPLETION_TIMEOUT_MS,
    });
    await expect(row).toHaveCSS('animation-name', animation);
  });
}

test.describe('in a browser in another time zone', () => {
  test.use({ timezoneId: 'Asia/Tokyo', locale: 'en-US' });

  test('dates and amounts keep the Brazilian format', async ({ page, api }) => {
    const order = await api.create({ amount: 1234.5 });
    const full = formatter.format(new Date(order.createdAt));

    await page.goto('/');
    const row = page.getByRole('row').filter({ hasText: order.customer });
    const visible = row.getByText(full.slice(0, -3)).filter({ visible: true });
    await expect(visible).toHaveCount(1);
    await expect(
      row.getByText(/^R\$\s1\.234,50$/).filter({ visible: true }),
    ).toHaveCount(1);

    await page.goto(`/orders/${order.id}`);
    await expect(page.getByText(full).first()).toBeVisible();
  });
});
