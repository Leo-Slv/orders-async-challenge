import { act, fireEvent, render, screen, within } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { readGolden } from '@/test/goldens';
import { jsonResponse, networkFailure, stubFetch } from '@/test/http';
import { buildOrderDetails, ORDER_ID } from '@/test/orders';
import { createWrapper, renderWithQuery } from '@/test/render';

import { OrderView } from './order-view';

let fetchMock: ReturnType<typeof stubFetch>;

beforeEach(() => {
  vi.useFakeTimers();
  fetchMock = stubFetch();
});

afterEach(() => {
  vi.useRealTimers();
});

const advance = (ms: number) => act(() => vi.advanceTimersByTimeAsync(ms));

function answerWith(body: unknown, status = 200) {
  fetchMock.mockImplementation(() =>
    Promise.resolve(jsonResponse(body, status)),
  );
}

async function renderView(id = ORDER_ID) {
  renderWithQuery(<OrderView id={id} />);
  await advance(10);
}

const liveTexts = () =>
  [...document.querySelectorAll('[aria-live]')].map(
    (region) => region.textContent,
  );
const stepTexts = () =>
  screen.getAllByRole('listitem').map((step) => step.textContent);

describe('OrderView', () => {
  it('shows every field, with the whole id', async () => {
    answerWith(buildOrderDetails());
    await renderView();

    expect(fetchMock.mock.calls[0]?.[0]).toBe(
      `http://localhost:8080/orders/${ORDER_ID}`,
    );
    expect(screen.getByText(ORDER_ID)).toBeInTheDocument();
    expect(screen.getByText('Maria Silva')).toBeInTheDocument();
    expect(screen.getByText('Teclado')).toBeInTheDocument();
    expect(screen.getByText(/199,90/)).toBeInTheDocument();
  });

  it('builds the timeline only from the history', async () => {
    answerWith(buildOrderDetails({ status: 'Processing' }));
    await renderView();

    expect(stepTexts()).toEqual([
      'Pendente15/12/2026, 10:45:30',
      'ProcessandoAtual15/12/2026, 10:45:31',
      'FinalizadoAinda não ocorreu',
    ]);
    // The style of a status is kept for the steps that were reached.
    const [, , completed] = screen.getAllByRole('listitem');
    expect(completed?.querySelector('.bg-status-completed')).toBeNull();
    const current = screen.getByRole('listitem', { current: 'step' });
    expect(within(current).getByText('Processando')).toBeInTheDocument();
  });

  it('follows the order until it is completed, and then stops', async () => {
    answerWith(buildOrderDetails({ status: 'Processing' }));
    await renderView();
    const region = screen.getByRole('status', { name: 'Mudanças de status' });
    expect(region).toBeEmptyDOMElement();

    answerWith(buildOrderDetails({ status: 'Completed' }));
    await advance(2_000);

    expect(region).toHaveTextContent('Pedido de Maria Silva: Finalizado');
    expect(stepTexts()[2]).toBe('FinalizadoAtual15/12/2026, 10:45:36');
    expect(screen.getByRole('listitem', { current: 'step' })).toHaveAttribute(
      'data-highlight',
    );
    expect(
      screen.getByText(/Pedido finalizado, sem novas atualizações\./),
    ).toBeInTheDocument();

    await advance(60_000);
    // Coming back to the tab does not query it again either.
    window.dispatchEvent(new Event('visibilitychange'));
    await advance(10);
    expect(fetchMock).toHaveBeenCalledTimes(2);
  });

  it.each(['an update', 'a failed update'])(
    'announces the completion only once after %s',
    async (previous) => {
      answerWith(buildOrderDetails({ status: 'Processing' }));
      await renderView();
      if (previous === 'a failed update') {
        fetchMock.mockRejectedValue(networkFailure());
        await advance(2_000);
        expect(
          screen.getByRole('status', { name: 'Atualização' }),
        ).toHaveTextContent('podem estar desatualizados');
      }

      const before = liveTexts();
      answerWith(buildOrderDetails({ status: 'Completed' }));
      await advance(2_000);
      // Emptying a region announces nothing.
      const announced = liveTexts().filter(
        (text, index) => text !== '' && text !== before[index],
      );

      expect(announced).toEqual(['Pedido de Maria Silva: Finalizado']);
    },
  );

  it('does not query a completed order again when it is reopened', async () => {
    answerWith(buildOrderDetails({ status: 'Completed' }));
    const wrapper = createWrapper();
    const first = render(<OrderView id={ORDER_ID} />, { wrapper });
    await advance(10);
    first.unmount();

    render(<OrderView id={ORDER_ID} />, { wrapper });
    await advance(10);

    expect(screen.getByText(ORDER_ID)).toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });

  it('cancels the request when the page is left', () => {
    fetchMock.mockReturnValue(new Promise(() => {}));
    const { unmount } = renderWithQuery(<OrderView id={ORDER_ID} />);
    unmount();

    expect(fetchMock.mock.calls[0]?.[1]?.signal?.aborted).toBe(true);
  });

  it.each([
    ['an unknown id', readGolden('Order_not_found'), 404],
    ['an id that is not a UUID', { code: 'validation_error' }, 400],
  ])('shows that %s was not found, and stops', async (_, body, status) => {
    answerWith(body, status);
    await renderView('abc');

    expect(
      screen.getByRole('heading', { name: 'Pedido não encontrado' }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole('link', { name: 'Ver todos os pedidos' }),
    ).toHaveAttribute('href', '/');

    await advance(60_000);
    window.dispatchEvent(new Event('visibilitychange'));
    await advance(10);
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });

  it('offers to try again when the first load fails', async () => {
    fetchMock.mockRejectedValue(networkFailure());
    await renderView();
    await advance(3_100);

    expect(screen.getByRole('alert')).toHaveTextContent(
      'Não foi possível carregar o pedido',
    );
    const button = screen.getByRole('button', { name: 'Tentar novamente' });
    button.focus();

    fireEvent.click(button);
    expect(button).toHaveAccessibleName('Tentando novamente…');
    expect(button).toHaveFocus();
    // The same two retries of the first load.
    await advance(3_100);
    expect(button).toHaveAccessibleName('Tentar novamente');
  });

  it.each([
    ['the order is loaded', 'Detalhe do pedido', buildOrderDetails(), 200],
    [
      'the order is not found',
      'Pedido não encontrado',
      readGolden('Order_not_found'),
      404,
    ],
  ])(
    'moves the focus to the heading when, after a retry, %s',
    async (_, name, body, status) => {
      answerWith({ id: 'unexpected' });
      await renderView();
      const button = screen.getByRole('button', { name: 'Tentar novamente' });
      button.focus();

      answerWith(body, status);
      fireEvent.click(button);
      await advance(10);

      expect(screen.getByRole('heading', { level: 1, name })).toHaveFocus();
    },
  );

  it('keeps the data and warns when an update fails', async () => {
    answerWith(buildOrderDetails());
    await renderView();
    fetchMock.mockRejectedValue(networkFailure());
    await advance(2_000);

    expect(screen.getByText('Maria Silva')).toBeInTheDocument();
    expect(
      screen.getByRole('status', { name: 'Atualização' }),
    ).toHaveTextContent('podem estar desatualizados');
  });
});
