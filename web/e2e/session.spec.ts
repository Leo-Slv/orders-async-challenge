import type { Page } from '@playwright/test';

import { expectNoViolations } from './axe';
import {
  API_URL,
  COMPLETION_TIMEOUT_MS,
  expect,
  newUser,
  RECOVERY_TIMEOUT_MS,
  registerUser,
  signIn,
  test,
  uniqueName,
} from './fixtures';

const heading = (page: Page) =>
  page.getByRole('heading', { name: 'Pedidos', exact: true });
const loginHeading = (page: Page) =>
  page.getByRole('heading', { name: 'Entrar' });
const leaveButton = (page: Page) => page.getByRole('button', { name: 'Sair' });

function countRefreshes(page: Page) {
  const refreshes = { count: 0 };
  page.on('request', (request) => {
    if (request.url() === `${API_URL}/auth/refresh`) {
      refreshes.count++;
    }
  });

  return refreshes;
}

/** Makes the real API refuse the next readings of the list, as it does with an expired token. */
async function spoilToken(page: Page, times: number) {
  await page.route(
    `${API_URL}/orders`,
    (route, request) =>
      route.continue({
        headers: { ...request.headers(), authorization: 'Bearer expired' },
      }),
    { times },
  );
}

async function fillLogin(page: Page, email: string, password: string) {
  await page.getByLabel('E-mail').fill(email);
  await page.getByLabel('Senha', { exact: true }).fill(password);
  await page.getByRole('button', { name: 'Entrar' }).click();
}

test.describe('from the registration on', () => {
  test.use({ signedIn: false });

  test('registers, follows an order until it is completed, leaves and enters again', async ({
    page,
  }) => {
    const user = newUser();
    const customer = uniqueName('Fluxo completo');
    await page.goto('/');
    await expect(loginHeading(page)).toBeVisible();
    await page.getByRole('link', { name: 'Criar conta' }).click();
    await page.getByLabel('Nome').fill(user.name);
    await page.getByLabel('E-mail').fill(user.email);
    await page.getByLabel('Senha', { exact: true }).fill(user.password);
    await page.getByRole('button', { name: 'Criar conta' }).click();

    await page.getByRole('button', { name: 'Novo pedido' }).click();
    await page.getByLabel('Cliente').fill(customer);
    await page.getByLabel('Produto').fill('Teclado');
    await page.getByLabel('Valor (R$)').fill('199,9');
    await page.getByRole('button', { name: 'Criar pedido' }).click();
    const row = page.getByRole('row').filter({ hasText: customer });
    await expect(row.getByText('Finalizado')).toBeVisible({
      timeout: COMPLETION_TIMEOUT_MS,
    });

    await leaveButton(page).click();
    await expect(loginHeading(page)).toBeVisible();
    await fillLogin(page, user.email, user.password);
    await expect(row).toBeVisible();
  });

  test('the login goes back to the order that was asked for', async ({
    page,
    request,
    api,
  }) => {
    const user = newUser();
    await registerUser(request, user);
    const order = await api.create();
    await page.goto(`/orders/${order.id}`);
    await expect(loginHeading(page)).toBeVisible();
    await expect(page.getByText(order.customer)).toHaveCount(0);

    await fillLogin(page, user.email, user.password);

    await expect(page.getByText(order.id, { exact: true })).toBeVisible();
    await expect(page).toHaveURL(new RegExp(`/orders/${order.id}$`));
  });
});

test('an expired token is renewed once, without leaving the page', async ({
  page,
  api,
}) => {
  const refreshes = countRefreshes(page);
  const order = await api.create();
  await spoilToken(page, 1);
  await page.goto('/');

  await expect(
    page.getByRole('row').filter({ hasText: order.customer }),
  ).toBeVisible();
  // One to load the page, and one for the refused reading.
  expect(refreshes.count).toBe(2);
  await expect(page).toHaveURL(/\/$/);
});

test('when the session ends, the login tells why and brings back', async ({
  page,
  context,
}) => {
  await page.goto('/');
  await expect(heading(page)).toBeVisible();
  await context.clearCookies();
  await spoilToken(page, 1);

  await expect(loginHeading(page)).toBeVisible({ timeout: 45_000 });
  await expect(
    page.getByText('Sua sessão terminou. Entre de novo.'),
  ).toBeVisible();
  await expectNoViolations(page);
});

test('a failure of the API to renew keeps the user and the data', async ({
  page,
  hub,
  api,
}) => {
  await hub.drop();
  const order = await api.create();
  const row = page.getByRole('row').filter({ hasText: order.customer });
  await page.goto('/');
  await expect(row).toBeVisible();

  await page.route(`${API_URL}/auth/refresh`, (route) =>
    route.fulfill({ status: 503, body: '' }),
  );
  await spoilToken(page, 1_000);
  await expect(page.getByText('podem estar desatualizados')).toBeVisible({
    timeout: RECOVERY_TIMEOUT_MS,
  });
  await expect(row).toBeVisible();

  await page.unrouteAll();
  await expect(page.getByText('podem estar desatualizados')).toHaveCount(0, {
    timeout: RECOVERY_TIMEOUT_MS,
  });
  await expect(row).toBeVisible();
});

test('a stopped API at the start is not taken for a lost session', async ({
  page,
}) => {
  await page.route(`${API_URL}/auth/refresh`, (route) => route.abort());
  await page.goto('/');
  await expect(
    page.getByRole('heading', { name: 'Não foi possível abrir a sua sessão' }),
  ).toBeVisible();
  await expectNoViolations(page);

  await page.unrouteAll();
  await page.getByRole('button', { name: 'Tentar novamente' }).press('Enter');
  await expect(heading(page)).toBeFocused();
});

test('leaving clears the session everywhere', async ({ page, context }) => {
  const other = await context.newPage();
  // Together, so that both renew the same cookie.
  await Promise.all([page.goto('/'), other.goto('/')]);
  await expect(heading(page)).toBeVisible();
  await expect(heading(other)).toBeVisible();

  await leaveButton(page).click();

  await expect(loginHeading(page)).toBeVisible();
  await expect(loginHeading(other)).toBeVisible();
  expect(await context.cookies(`${API_URL}/auth`)).toEqual([]);
  await page.goBack().catch(() => {});
  await page.goto('/');
  await expect(loginHeading(page)).toBeVisible();
  await expect(page.getByRole('table')).toHaveCount(0);
});

test.describe('in a tab that went back to the registration', () => {
  test.use({ signedIn: false });

  test('leaving in another tab also ends the session', async ({
    page,
    context,
    request,
  }) => {
    const user = newUser();
    await registerUser(request, user);
    await page.goto('/login');
    await page.getByRole('link', { name: 'Criar conta' }).click();
    await page.getByRole('link', { name: 'Entrar' }).click();
    // The registration has the same fields, and would be filled before it gives way to the login.
    await expect(loginHeading(page)).toBeVisible();
    await fillLogin(page, user.email, user.password);
    await expect(heading(page)).toBeVisible();
    const other = await context.newPage();
    await other.goto('/');
    await expect(heading(other)).toBeVisible();
    // Without loading the page again, so the session is still in its memory.
    await page.goBack();
    await expect(heading(page)).toHaveCount(0);

    await leaveButton(other).click();
    await expect(loginHeading(other)).toBeVisible();
    await page.goForward();

    await expect(loginHeading(page)).toBeVisible();
    await expect(page.getByRole('table')).toHaveCount(0);
  });
});

test('does not pretend to have left while the API is stopped', async ({
  page,
}) => {
  await page.goto('/');
  await expect(heading(page)).toBeVisible();
  await page.route(`${API_URL}/auth/logout`, (route) => route.abort());
  await leaveButton(page).press('Enter');

  await expect(
    page.getByRole('alert').filter({ hasText: 'Não foi possível sair' }),
  ).toBeVisible();
  await expectNoViolations(page);
  await page.unrouteAll();
  await leaveButton(page).press('Enter');
  await expect(loginHeading(page)).toBeVisible();
});

test('reloading in the middle of a renewal does not end the session', async ({
  page,
}) => {
  await page.goto('/');
  for (let time = 0; time < 4; time++) {
    const renewing = page.waitForRequest(`${API_URL}/auth/refresh`);
    void page.reload({ waitUntil: 'commit' }).catch(() => {});
    await renewing;
  }
  await page.goto('/');

  await expect(heading(page)).toBeVisible();
});

test('two tabs renew at the same time and both stay in', async ({
  page,
  context,
}) => {
  const other = await context.newPage();
  for (let time = 0; time < 3; time++) {
    await Promise.all([page.goto('/'), other.goto('/')]);
    await expect(heading(page)).toBeVisible();
    await expect(heading(other)).toBeVisible();
  }
});

test('a long name fits in the header from 320 px on', async ({
  browser,
  baseURL,
}) => {
  const context = await browser.newContext({
    viewport: { width: 320, height: 640 },
  });
  await signIn(context, { ...newUser(), name: 'W'.repeat(100) });
  const page = await context.newPage();
  await page.goto(`${baseURL}/`);

  await expect(leaveButton(page)).toBeInViewport({ ratio: 1 });
  expect(
    await page.evaluate(
      () =>
        document.documentElement.scrollWidth -
        document.documentElement.clientWidth,
    ),
  ).toBe(0);
  await context.close();
});
