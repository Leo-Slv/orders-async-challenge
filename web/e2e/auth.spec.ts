import { expectNoViolations } from './axe';
import {
  API_URL,
  expect,
  newUser,
  registerUser,
  signIn,
  test,
} from './fixtures';

test.use({ signedIn: false });

const REFRESH_COOKIE = 'orderflow_refresh';

for (const { path, labels, submit } of [
  { path: '/login', labels: ['E-mail', 'Senha'], submit: 'Entrar' },
  {
    path: '/register',
    labels: ['Nome', 'E-mail', 'Senha'],
    submit: 'Criar conta',
  },
]) {
  test(`${path} works only with the keyboard, and keeps the password out of the address`, async ({
    page,
    context,
    request,
    baseURL,
  }) => {
    const user = newUser();
    if (path === '/login') {
      await registerUser(request, user);
    }
    const values: Record<string, string> = {
      Nome: user.name,
      'E-mail': user.email,
      Senha: user.password,
    };
    const requests: string[] = [];
    page.on('request', (sent) =>
      requests.push(`${sent.method()} ${sent.url()}`),
    );
    await page.goto(path);
    await expectNoViolations(page);

    const button = page.getByRole('button', { name: submit });
    await expect(button).toBeEnabled();
    const first = page.getByLabel(labels[0]!, { exact: true });
    await first.focus();
    await page.keyboard.press('Enter');
    await expect(first).toBeFocused();
    await expect(first).toHaveAttribute('aria-invalid', 'true');
    await expectNoViolations(page);
    expect(requests.filter((sent) => sent.includes(API_URL))).toEqual([]);

    for (const label of labels) {
      await expect(page.getByLabel(label, { exact: true })).toBeFocused();
      await page.keyboard.type(values[label]!);
      await page.keyboard.press('Tab');
    }
    await expect(
      page.getByRole('button', { name: 'Mostrar senha' }),
    ).toBeFocused();
    await page.keyboard.press('Tab');
    await expect(button).toBeFocused();
    await page.keyboard.press('Enter');

    await expect(
      page.getByRole('heading', { name: 'Pedidos', exact: true }),
    ).toBeVisible();
    await expect(
      page.getByRole('banner').getByText(user.name, { exact: true }),
    ).toBeVisible();
    expect(page.url()).toBe(`${baseURL}/`);
    expect(requests.join()).not.toContain(user.password);
    expect(
      await page.evaluate(() => localStorage.length + sessionStorage.length),
    ).toBe(0);

    const [cookie, ...others] = await context.cookies(`${API_URL}/auth`);
    expect(others).toEqual([]);
    expect(cookie).toMatchObject({
      name: REFRESH_COOKIE,
      httpOnly: true,
      sameSite: 'Strict',
      path: '/auth',
      domain: new URL(API_URL).hostname,
    });
    expect(await page.evaluate(() => document.cookie)).toBe('');
  });
}

test('a wrong password keeps the values and moves the focus to the message', async ({
  page,
  request,
}) => {
  const user = newUser();
  await registerUser(request, user);
  await page.goto('/login');
  await page.getByLabel('E-mail').fill(user.email);
  await page.getByLabel('Senha', { exact: true }).fill('outra senha');
  await page.getByRole('button', { name: 'Entrar' }).click();

  const alert = page.getByRole('alert').filter({ hasText: 'incorretos' });
  await expect(alert).toBeFocused();
  await expect(page.getByLabel('E-mail')).toHaveValue(user.email);
  await expectNoViolations(page);

  await page.getByLabel('Senha', { exact: true }).fill(user.password);
  await page.getByRole('button', { name: 'Entrar' }).click();
  await expect(page.getByRole('button', { name: 'Sair' })).toBeVisible();
});

test('repeated attempts with the same e-mail are limited, and the screen says for how long', async ({
  page,
  request,
}) => {
  const user = newUser();
  await registerUser(request, user);
  for (let attempt = 0; attempt < 5; attempt++) {
    const refused = await request.post(`${API_URL}/auth/login`, {
      data: { email: user.email, password: 'outra senha' },
    });
    expect(refused.status()).toBe(401);
  }

  await page.goto('/login');
  await page.getByLabel('E-mail').fill(user.email);
  await page.getByLabel('Senha', { exact: true }).fill(user.password);
  await page.getByRole('button', { name: 'Entrar' }).click();

  await expect(
    page.getByRole('alert').filter({ hasText: 'Aguarde 5 minutos' }),
  ).toBeFocused();
  await expect(page).toHaveURL(/\/login$/);
});

test('an e-mail already in use is shown in its field', async ({
  page,
  request,
}) => {
  const user = newUser();
  await registerUser(request, user);
  await page.goto('/register');
  await page.getByLabel('Nome').fill('Outra pessoa');
  await page.getByLabel('E-mail').fill(user.email.toUpperCase());
  await page.getByLabel('Senha', { exact: true }).fill(user.password);
  await page.getByRole('button', { name: 'Criar conta' }).click();

  await expect(page.getByLabel('E-mail')).toBeFocused();
  await expect(page.getByLabel('E-mail')).toHaveAccessibleDescription(
    'Já existe uma conta com este e-mail.',
  );
  await expectNoViolations(page);
});

test('without JavaScript, the password cannot be sent in the URL', async ({
  browser,
  baseURL,
}) => {
  const context = await browser.newContext({ javaScriptEnabled: false });
  const page = await context.newPage();
  await page.goto(`${baseURL}/login`);
  await page.getByLabel('Senha', { exact: true }).fill('uma senha');
  await page.getByLabel('Senha', { exact: true }).press('Enter');

  expect(page.url()).toBe(`${baseURL}/login`);
  await context.close();
});

test('the two screens lead to each other, and not to the orders', async ({
  page,
}) => {
  await page.goto('/login');
  await page.getByRole('link', { name: 'Criar conta' }).click();
  await expect(
    page.getByRole('heading', { name: 'Criar conta' }),
  ).toBeVisible();
  await page.getByRole('link', { name: 'OrderFlow' }).click();
  await expect(page.getByRole('heading', { name: 'Entrar' })).toBeVisible();
  await expect(page).toHaveURL(/\/login$/);
});

test('the fonts come from the site itself', async ({
  page,
  context,
  baseURL,
  api,
}) => {
  await signIn(context);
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
