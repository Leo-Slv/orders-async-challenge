import {
  API_URL,
  expect,
  RECOVERY_TIMEOUT_MS,
  test,
  uniqueName,
} from './fixtures';

test('keeps the data while the network is down, and recovers without reloading', async ({
  page,
  context,
  hub,
  api,
}) => {
  const order = await api.create();
  await page.goto('/');
  const row = page.getByRole('row').filter({ hasText: order.customer });
  const indicator = page.getByRole('status', { name: 'Atualização' });
  await expect(row).toBeVisible();
  await expect(indicator).toHaveText('Atualização em tempo real ativa.');

  // Without this, the page would only notice the lost connection after 15 seconds.
  await hub.drop();
  await context.setOffline(true);
  // Up to 10 seconds between updates when every order is completed.
  await expect(indicator).toContainText('podem estar desatualizados');
  await expect(row).toBeVisible();

  const createdMeanwhile = await api.create();
  hub.restore();
  await context.setOffline(false);
  await expect(indicator).toHaveText('Atualização em tempo real ativa.', {
    timeout: RECOVERY_TIMEOUT_MS,
  });
  await expect(
    page.getByRole('row').filter({ hasText: createdMeanwhile.customer }),
  ).toBeVisible();
});

test('a failed creation keeps the values and is never sent again', async ({
  page,
  context,
  api,
}) => {
  const customer = uniqueName('Sem rede');
  let posts = 0;
  page.on('request', (request) => {
    if (request.method() === 'POST' && request.url() === `${API_URL}/orders`) {
      posts++;
    }
  });

  await page.goto('/');
  const indicator = page.getByRole('status', {
    name: 'Atualização',
    includeHidden: true,
  });
  await page.getByRole('button', { name: 'Novo pedido' }).click();
  await page.getByLabel('Cliente').fill(customer);
  await page.getByLabel('Produto').fill('Teclado');
  await page.getByLabel('Valor (R$)').fill('199,9');

  await context.setOffline(true);
  await page.getByRole('button', { name: 'Criar pedido' }).click();

  await expect(page.getByRole('alert')).toContainText(
    'O pedido pode ter sido criado: confira a lista',
  );
  await expect(page.getByLabel('Cliente')).toHaveValue(customer);
  await expect(page.getByLabel('Produto')).toHaveValue('Teclado');
  await expect(page.getByLabel('Valor (R$)')).toHaveValue('199,90');
  await expect(indicator).toContainText('podem estar desatualizados');

  // The list recovers by itself, and the creation does not.
  await context.setOffline(false);
  await expect(indicator).toHaveText('Atualização em tempo real ativa.', {
    timeout: RECOVERY_TIMEOUT_MS,
  });
  expect(posts).toBe(1);
  expect(await api.listText()).not.toContain(customer);
});

test('a retry that works moves the focus to the heading', async ({
  page,
  hub,
  api,
}) => {
  // Connecting would read the list by itself, at the same time as the retry.
  await hub.drop();
  const order = await api.create();
  await page.route(`${API_URL}/orders`, (route) => route.abort());
  await page.goto('/');
  const retry = page.getByRole('button', { name: 'Tentar novamente' });
  await retry.focus();
  await page.keyboard.press('Enter');
  await page.unrouteAll();

  await expect(
    page.getByRole('row').filter({ hasText: order.customer }),
  ).toBeVisible();
  await expect(
    page.getByRole('heading', { name: 'Pedidos', exact: true }),
  ).toBeFocused();
});
