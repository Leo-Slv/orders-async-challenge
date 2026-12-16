import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { renderToString } from 'react-dom/server';
import { beforeEach, describe, expect, it } from 'vitest';

import { stubFetch } from '@/test/http';

import { LoginForm } from './login-form';
import { RegisterForm } from './register-form';

// Made-up values: the domain is reserved for examples, and the passwords are only a length.
const EMAIL = 'maria@example.com';
const SHORT = 'x'.repeat(5);
const LONG_ENOUGH = 'x'.repeat(8);

let fetchMock: ReturnType<typeof stubFetch>;

beforeEach(() => {
  fetchMock = stubFetch();
});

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

  it('says that it is not available yet, keeps the values and sends nothing', async () => {
    const user = userEvent.setup();
    render(<LoginForm />);
    await user.type(email(), EMAIL);
    await user.type(password(), `${SHORT}{Enter}`);

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('O login ainda não está disponível.');
    expect(alert).toHaveFocus();
    expect(email()).toHaveValue(EMAIL);
    expect(password()).toHaveValue(SHORT);
    expect(fetchMock).not.toHaveBeenCalled();

    await user.click(submit());
    await waitFor(() => expect(screen.getByRole('alert')).toHaveFocus());
    expect(screen.getByRole('alert')).not.toBe(alert);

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

  it('says that it is not available yet, and sends nothing', async () => {
    const user = userEvent.setup();
    render(<RegisterForm />);
    await user.type(name(), 'Maria');
    await user.type(email(), EMAIL);
    await user.type(password(), `${LONG_ENOUGH}{Enter}`);

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'A criação de contas ainda não está disponível.',
    );
    expect(fetchMock).not.toHaveBeenCalled();
  });
});
