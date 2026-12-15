import { fireEvent, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';

import { readGolden } from '@/test/goldens';
import { jsonResponse, networkFailure, stubFetch } from '@/test/http';
import { buildOrder } from '@/test/orders';
import { renderWithQuery } from '@/test/render';

import type { Order } from '../model/order';
import { OrdersView } from './orders-view';

let orders: Order[];
let answerPost: () => Promise<Response>;
let fetchMock: ReturnType<typeof stubFetch>;

beforeEach(() => {
  orders = [];
  answerPost = () => Promise.resolve(jsonResponse(buildOrder(), 201));
  fetchMock = stubFetch();
  fetchMock.mockImplementation((_, init) =>
    init?.method === 'POST'
      ? answerPost()
      : Promise.resolve(jsonResponse(orders)),
  );
});

const posts = () =>
  fetchMock.mock.calls.filter(([, init]) => init?.method === 'POST');
const lists = () =>
  fetchMock.mock.calls.filter(([, init]) => init?.method === 'GET');
const customer = () => screen.getByLabelText('Cliente');
const product = () => screen.getByLabelText('Produto');
const amount = () => screen.getByLabelText('Valor (R$)');
const submit = () => screen.getByRole('button', { name: 'Criar pedido' });
const opener = () => screen.getByRole('button', { name: 'Novo pedido' });

async function openForm() {
  const user = userEvent.setup();
  renderWithQuery(<OrdersView />);
  await user.click(opener());

  return user;
}

async function openFilledForm() {
  const user = await openForm();
  await user.type(customer(), 'Maria Silva');
  await user.type(product(), 'Teclado');
  await user.type(amount(), '199,9');

  return user;
}

/** Holds the answer, so the test can look at the form while the request is pending. */
function holdPost() {
  const { promise, resolve } = Promise.withResolvers<Response>();
  answerPost = () => promise;

  return resolve;
}

describe('validation', () => {
  it('shows each error in its field, focuses the first and sends nothing', async () => {
    const user = await openForm();
    await user.click(submit());

    await waitFor(() => expect(customer()).toHaveFocus());
    expect(customer()).toBeInvalid();
    expect(customer()).toHaveAccessibleDescription(
      'O cliente não pode ficar em branco.',
    );
    expect(product()).toHaveAccessibleDescription(
      'O produto não pode ficar em branco.',
    );
    expect(amount()).toHaveAccessibleDescription('Informe o valor.');
    expect(posts()).toHaveLength(0);
  });

  it('rewrites the amount in full when leaving the field', async () => {
    const user = await openForm();
    await user.type(amount(), '1.234');
    await user.tab();

    expect(amount()).toHaveValue('1.234,00');
  });

  it('shows the field errors of the API in the same place', async () => {
    answerPost = () =>
      Promise.resolve(jsonResponse(readGolden('Invalid_order'), 400));
    const user = await openFilledForm();
    await user.click(submit());

    await waitFor(() =>
      expect(product()).toHaveAccessibleDescription(
        'Informe o produto como texto.',
      ),
    );
    expect(amount()).toHaveAccessibleDescription(
      'O valor deve ser maior que zero.',
    );
    expect(customer()).toHaveFocus();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });
});

describe('sending', () => {
  it('sends once, locks the dialog and confirms only after the answer', async () => {
    const release = holdPost();
    const user = await openFilledForm();
    // In the same instant, before the button can be disabled.
    fireEvent.click(submit());
    fireEvent.click(submit());

    const sending = await screen.findByRole('button', { name: 'Criando…' });
    expect(sending).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Cancelar' })).toBeDisabled();
    await user.keyboard('{Escape}');
    expect(screen.getByRole('dialog')).toBeInTheDocument();
    expect(screen.queryByText(/criado,/)).not.toBeInTheDocument();

    orders = [buildOrder()];
    release(jsonResponse(buildOrder(), 201));

    expect(
      await screen.findByRole('link', { name: 'Ver pedido' }),
    ).toHaveAttribute('href', `/orders/${buildOrder().id}`);
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(
      screen.getByRole('status', { name: 'Criação de pedido' }),
    ).toHaveTextContent(
      'Pedido de Maria Silva criado, no valor de R$ 199,90. Ver pedido',
    );
    expect(opener()).toHaveFocus();
    expect(await screen.findByRole('table')).toBeInTheDocument();
    expect(posts()).toHaveLength(1);
    expect(posts()[0]?.[1]?.body).toBe(
      '{"customer":"Maria Silva","product":"Teclado","amount":199.9}',
    );
  });

  it('starts empty after a success', async () => {
    const user = await openFilledForm();
    await user.click(submit());
    await screen.findByRole('link', { name: 'Ver pedido' });
    await user.click(opener());

    expect(customer()).toHaveValue('');
    expect(amount()).toHaveValue('');
  });
});

describe('failure', () => {
  it.each<[string, () => Promise<Response>]>([
    ['a network failure', () => Promise.reject(networkFailure())],
    [
      'a server error',
      () => Promise.resolve(jsonResponse({ code: 'internal_error' }, 500)),
    ],
    [
      'an unreadable success',
      () => Promise.resolve(new Response('', { status: 201 })),
    ],
  ])(
    'after %s, warns that the order may exist and keeps the values',
    async (_, answer) => {
      answerPost = answer;
      const user = await openFilledForm();
      await user.click(submit());

      const alert = await screen.findByRole('alert');
      expect(alert).toHaveTextContent('O pedido pode ter sido criado');
      expect(alert).toHaveFocus();
      expect(customer()).toHaveValue('Maria Silva');
      expect(product()).toHaveValue('Teclado');
      expect(amount()).toHaveValue('199,90');
      expect(submit()).toBeEnabled();
      expect(posts()).toHaveLength(1);
      // One for the page and one for the failure, without waiting for the next polling cycle.
      await waitFor(() => expect(lists()).toHaveLength(2));
    },
  );

  it('does not suggest that a refused order may exist', async () => {
    answerPost = () =>
      Promise.resolve(jsonResponse({ code: 'unsupported_media_type' }, 415));
    const user = await openFilledForm();
    await user.click(submit());

    expect(await screen.findByRole('alert')).not.toHaveTextContent(
      'pode ter sido criado',
    );
    expect(lists()).toHaveLength(1);
  });

  it('keeps the values while the user checks the list, and can send again', async () => {
    const succeed = answerPost;
    answerPost = () => Promise.reject(networkFailure());
    const user = await openFilledForm();
    await user.click(submit());
    await screen.findByRole('alert');

    await user.keyboard('{Escape}');
    expect(opener()).toHaveFocus();
    await user.click(opener());
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(customer()).toHaveValue('Maria Silva');

    answerPost = succeed;
    await user.click(submit());
    await screen.findByRole('link', { name: 'Ver pedido' });
    expect(posts()).toHaveLength(2);
  });
});

it('returns the focus to the button that opened the dialog', async () => {
  const user = userEvent.setup();
  renderWithQuery(<OrdersView />);
  const first = await screen.findByRole('button', {
    name: 'Criar o primeiro pedido',
  });
  await user.click(first);
  await user.click(screen.getByRole('button', { name: 'Cancelar' }));

  await waitFor(() => expect(first).toHaveFocus());
});
