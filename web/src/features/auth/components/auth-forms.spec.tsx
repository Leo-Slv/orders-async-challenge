import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { renderToString } from 'react-dom/server';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { jsonResponse, networkFailure, stubFetch } from '@/test/http';
import { router } from '@/test/router';
import { sessionBody } from '@/test/session';

import { LoginForm } from './login-form';
import { RegisterForm } from './register-form';

vi.mock('next/navigation', () => import('@/test/router'));

// Made-up values: the domain is reserved for examples, and the passwords are only a length.
const EMAIL = 'maria@example.com';
const SHORT = 'x'.repeat(5);
const LONG_ENOUGH = 'x'.repeat(8);

let fetchMock: ReturnType<typeof stubFetch>;

beforeEach(() => {
  fetchMock = stubFetch();
  router.replace.mockReset();
  window.history.replaceState(null, '', '/login');
});

const problem = (status: number, code: string, errors?: object) =>
  jsonResponse({ status, code, errors }, status);
const sent = () => fetchMock.mock.calls.at(-1) ?? [];

const name = () => screen.getByLabelText('Nome');
const email = () => screen.getByLabelText('E-mail');
const password = () => screen.getByLabelText('Senha');

describe('login', () => {
  const submit = () => screen.getByRole('button', { name: 'Entrar' });

  it('shows each error in its field and focuses the first', async () => {
    render(<LoginForm />);
    await userEvent.click(submit());

    await waitFor(() => expect(email()).toHaveFocus());
    expect(email()).toBeInvalid();
    expect(email()).toHaveAccessibleDescription(
      'O e-mail não pode ficar em branco.',
    );
    expect(password()).toHaveAccessibleDescription(
      'A senha não pode ficar em branco.',
    );
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it.each([
    ['/login', '/'],
    ['/login?next=%2Forders%2Fabc', '/orders/abc'],
    ['/login?next=https%3A%2F%2Fexample.com', '/'],
  ])('enters from %s and goes to %s', async (address, destination) => {
    window.history.replaceState(null, '', address);
    const answer = Promise.withResolvers<Response>();
    fetchMock.mockReturnValue(answer.promise);
    const user = userEvent.setup();
    render(<LoginForm />);
    await user.type(email(), ` ${EMAIL} `);
    await user.type(password(), `${SHORT}{Enter}{Enter}`);

    const pending = await screen.findByRole('button', { name: 'Entrando…' });
    expect(pending).toBeDisabled();
    expect(email()).toHaveAttribute('readonly');
    answer.resolve(jsonResponse(sessionBody()));

    await waitFor(() =>
      expect(router.replace.mock.calls).toEqual([[destination]]),
    );
    expect(pending).toBeDisabled();
    expect(fetchMock).toHaveBeenCalledTimes(1);
    expect(sent()[0]).toBe('http://localhost:8080/auth/login');
    expect(sent()[1]).toMatchObject({
      credentials: 'include',
      body: JSON.stringify({ email: EMAIL, password: SHORT }),
    });
  });

  it.each([
    [
      () => Promise.resolve(problem(401, 'invalid_credentials')),
      'E-mail ou senha incorretos.',
    ],
    [
      () => Promise.resolve(problem(429, 'login_rate_limited')),
      'Foram feitas muitas tentativas com este e-mail.',
    ],
    [
      () => Promise.reject(networkFailure()),
      'Não foi possível conectar à API.',
    ],
  ])('keeps the values after a failure, %#', async (answer, message) => {
    fetchMock.mockImplementation(answer);
    const user = userEvent.setup();
    render(<LoginForm />);
    await user.type(email(), EMAIL);
    await user.type(password(), `${SHORT}{Enter}`);

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent(message);
    expect(alert).toHaveFocus();
    expect(email()).toHaveValue(EMAIL);
    expect(password()).toHaveValue(SHORT);
    expect(router.replace).not.toHaveBeenCalled();

    await user.click(submit());
    await waitFor(() => expect(screen.getByRole('alert')).toHaveFocus());
    expect(screen.getByRole('alert')).not.toBe(alert);
    expect(fetchMock).toHaveBeenCalledTimes(2);

    await user.type(email(), '!');
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('shows and hides the password', async () => {
    render(<LoginForm />);
    expect(password()).toHaveAttribute('type', 'password');
    await userEvent.click(
      screen.getByRole('button', { name: 'Mostrar senha' }),
    );
    expect(password()).toHaveAttribute('type', 'text');
    await userEvent.click(
      screen.getByRole('button', { name: 'Ocultar senha' }),
    );
    expect(password()).toHaveAttribute('type', 'password');
  });

  it.each([<LoginForm key="login" />, <RegisterForm key="register" />])(
    'cannot be sent by the browser before the hydration',
    (form) => {
      const page = document.createElement('div');
      page.innerHTML = renderToString(form);

      expect(page.querySelector('[type=submit]')).toBeDisabled();
    },
  );
});

describe('registration', () => {
  const submit = () => screen.getByRole('button', { name: 'Criar conta' });

  it('requires every field, and keeps the hint of the password', async () => {
    render(<RegisterForm />);
    expect(password()).toHaveAccessibleDescription(
      'Use pelo menos 8 caracteres.',
    );
    await userEvent.click(submit());

    await waitFor(() => expect(name()).toHaveFocus());
    expect(name()).toHaveAccessibleDescription(
      'O nome não pode ficar em branco.',
    );
    expect(email()).toBeInvalid();
    expect(password()).toHaveAccessibleDescription(
      'A senha não pode ficar em branco. Use pelo menos 8 caracteres.',
    );
  });

  async function fillAndSend() {
    const user = userEvent.setup();
    render(<RegisterForm />);
    await user.type(name(), 'Maria');
    await user.type(email(), EMAIL);
    await user.type(password(), `${LONG_ENOUGH}{Enter}`);
  }

  it('creates the account and enters', async () => {
    fetchMock.mockResolvedValue(jsonResponse(sessionBody(), 201));
    await fillAndSend();

    await waitFor(() => expect(router.replace).toHaveBeenCalledWith('/'));
    expect(sent()[0]).toBe('http://localhost:8080/auth/register');
    expect(sent()[1]?.body).toBe(
      JSON.stringify({ name: 'Maria', email: EMAIL, password: LONG_ENOUGH }),
    );
  });

  it('shows an e-mail already in use in its own field', async () => {
    fetchMock.mockResolvedValue(problem(409, 'email_already_registered'));
    await fillAndSend();

    await waitFor(() => expect(email()).toHaveFocus());
    expect(email()).toHaveAccessibleDescription(
      'Já existe uma conta com este e-mail.',
    );
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(password()).toHaveValue(LONG_ENOUGH);
  });

  it('shows what only the API refused in each field', async () => {
    fetchMock.mockResolvedValue(
      problem(400, 'validation_error', {
        name: ['Nome recusado.'],
        password: ['Senha recusada.'],
      }),
    );
    await fillAndSend();

    await waitFor(() => expect(name()).toHaveFocus());
    expect(name()).toHaveAccessibleDescription('Nome recusado.');
    expect(password()).toHaveAccessibleDescription(
      'Senha recusada. Use pelo menos 8 caracteres.',
    );
  });
});
