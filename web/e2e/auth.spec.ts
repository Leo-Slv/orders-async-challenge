import { randomUUID } from 'node:crypto';

import { expectNoViolations } from './axe';
import { API_URL, expect, test } from './fixtures';

// Made-up values. The password is unique, so that it can be looked for in the requests.
const EMAIL = 'maria@example.com';
const PASSWORD = randomUUID();

for (const { path, fill, submit, message } of [
  {
    path: '/login',
    fill: { 'E-mail': EMAIL, Senha: PASSWORD },
    submit: 'Entrar',
    message: 'O login ainda não está disponível.',
  },
  {
    path: '/register',
    fill: { Nome: 'Maria', 'E-mail': EMAIL, Senha: PASSWORD },
    submit: 'Criar conta',
    message: 'A criação de contas ainda não está disponível.',
  },
]) {
  test(`${path} validates only with the keyboard, and nothing leaves the browser`, async ({
    page,
    baseURL,
  }) => {
    const requests: string[] = [];
    page.on('request', (request) =>
      requests.push(`${request.method()} ${request.url()}`),
    );
    page.on('websocket', (socket) => requests.push(socket.url()));
    await page.goto(path);
    await expectNoViolations(page);

    const button = page.getByRole('button', { name: submit });
    await expect(button).toBeEnabled();
    const first = page.getByLabel(Object.keys(fill)[0]!, { exact: true });
    await first.focus();
    await page.keyboard.press('Enter');
    await expect(first).toBeFocused();
    await expect(first).toHaveAttribute('aria-invalid', 'true');
    await expectNoViolations(page);

    for (const [label, value] of Object.entries(fill)) {
      await expect(page.getByLabel(label, { exact: true })).toBeFocused();
      await page.keyboard.type(value);
      await page.keyboard.press('Tab');
    }
    await expect(
      page.getByRole('button', { name: 'Mostrar senha' }),
    ).toBeFocused();
    await page.keyboard.press('Tab');
    await expect(button).toBeFocused();
    await page.keyboard.press('Enter');

    await expect(
      page.getByRole('alert').filter({ hasText: message }),
    ).toBeFocused();
    await expectNoViolations(page);
    expect(new URL(page.url()).search).toBe('');
    expect(requests.filter((request) => request.includes(API_URL))).toEqual([]);
    expect(
      requests.filter((request) => !request.startsWith(`GET ${baseURL}`)),
    ).toEqual([]);
    expect(requests.join()).not.toContain(PASSWORD);
    expect(
      await page.evaluate(() => localStorage.length + sessionStorage.length),
    ).toBe(0);
  });
}

test('without JavaScript, the password cannot be sent in the URL', async ({
  browser,
  baseURL,
}) => {
  const context = await browser.newContext({ javaScriptEnabled: false });
  const page = await context.newPage();
  await page.goto(`${baseURL}/login`);
  await page.getByLabel('Senha', { exact: true }).fill(PASSWORD);
  await page.getByLabel('Senha', { exact: true }).press('Enter');

  expect(page.url()).toBe(`${baseURL}/login`);
  await context.close();
});

test('the two screens lead to each other and to the orders', async ({
  page,
}) => {
  await page.goto('/login');
  await page.getByRole('link', { name: 'Criar conta' }).click();
  await expect(
    page.getByRole('heading', { name: 'Criar conta' }),
  ).toBeVisible();
  await page.getByRole('link', { name: 'Entrar' }).click();
  await expect(page.getByRole('heading', { name: 'Entrar' })).toBeVisible();
  await page.getByRole('link', { name: 'OrderFlow' }).click();
  await expect(
    page.getByRole('heading', { name: 'Pedidos', exact: true }),
  ).toBeVisible();
});

test('the fonts come from the site itself', async ({ page, baseURL, api }) => {
  await api.create();
  const others: string[] = [];
  page.on('request', (request) => {
    const { origin } = new URL(request.url());
    if (origin !== baseURL && origin !== API_URL) {
      others.push(request.url());
    }
  });
  await page.goto('/');
  await expect(page.getByRole('table')).toBeVisible();

  expect(
    await page.evaluate(async () => {
      await document.fonts.ready;
      return [...document.fonts]
        .filter((font) => font.status === 'loaded')
        .map((font) => font.family.replaceAll('"', ''));
    }),
  ).toEqual(
    expect.arrayContaining(['Inter Variable', 'JetBrains Mono Variable']),
  );
  expect(others).toEqual([]);
});
