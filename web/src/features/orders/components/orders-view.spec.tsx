import { act, fireEvent, screen, within } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { jsonResponse, networkFailure, stubFetch } from '@/test/http';
import { buildOrder, ORDER_ID, OTHER_ORDER_ID } from '@/test/orders';
import { renderWithQuery } from '@/test/render';

import { OrdersView } from './orders-view';

let fetchMock: ReturnType<typeof stubFetch>;

beforeEach(() => {
  vi.useFakeTimers();
  fetchMock = stubFetch();
});

afterEach(() => {
  vi.useRealTimers();
});

const advance = (ms: number) => act(() => vi.advanceTimersByTimeAsync(ms));

function answerWith(...orders: ReturnType<typeof buildOrder>[]) {
  fetchMock.mockImplementation(() => Promise.resolve(jsonResponse(orders)));
}

async function renderView() {
  renderWithQuery(<OrdersView />);
  await advance(10);
}

const announcer = () =>
  screen.getByRole('status', { name: 'Mudanças de status' });
const rowOf = (name: string) =>
  screen.getByRole('row', { name: new RegExp(name) });

describe('states', () => {
  it('shows a skeleton during the first load', () => {
    fetchMock.mockReturnValue(new Promise(() => {}));
    renderWithQuery(<OrdersView />);

    expect(screen.getByText('Carregando pedidos…')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('shows every field of the orders, with a link to the details', async () => {
    answerWith(buildOrder());
    await renderView();

    const row = within(screen.getByRole('table', { name: 'Pedidos' }));
    expect(row.getAllByText('Maria Silva')).not.toHaveLength(0);
    expect(row.getAllByText('Teclado')).not.toHaveLength(0);
    expect(row.getAllByText(/199,90/)).not.toHaveLength(0);
    expect(row.getAllByText('15/12/2026, 10:45')).not.toHaveLength(0);
    expect(row.getByText('Pendente')).toBeInTheDocument();
    expect(
      row.getByRole('link', { name: 'Ver pedido 8e1b0c47' }),
    ).toHaveAttribute('href', `/orders/${ORDER_ID}`);
  });

  it('offers to create the first order when the list is empty', async () => {
    answerWith();
    await renderView();

    fireEvent.click(
      screen.getByRole('button', { name: 'Criar o primeiro pedido' }),
    );

    expect(screen.getByRole('dialog')).toBeInTheDocument();
  });

  it('shows an error, never the empty list, when the first load fails', async () => {
    fetchMock.mockRejectedValue(networkFailure());
    await renderView();
    // Two retries, after 1 and 2 seconds.
    await advance(3_100);

    expect(fetchMock).toHaveBeenCalledTimes(3);
    expect(screen.getByRole('alert')).toHaveTextContent(
      'Não foi possível conectar à API.',
    );
    expect(screen.queryByText('Ainda não há pedidos.')).not.toBeInTheDocument();

    answerWith(buildOrder());
    fireEvent.click(screen.getByRole('button', { name: 'Tentar novamente' }));
    await advance(10);

    expect(screen.getByRole('table')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('shows that it is trying again, and announces a new failure', async () => {
    fetchMock.mockResolvedValue(jsonResponse([{ id: 'unexpected' }]));
    await renderView();
    const alert = screen.getByRole('alert');
    const button = screen.getByRole('button', { name: 'Tentar novamente' });
    button.focus();

    const { promise, resolve } = Promise.withResolvers<Response>();
    fetchMock.mockReturnValue(promise);
    fireEvent.click(button);
    await advance(10);

    expect(button).toHaveAccessibleName('Tentando novamente…');
    expect(button).toHaveAttribute('aria-disabled', 'true');
    expect(button).toHaveFocus();
    fireEvent.click(button);
    expect(fetchMock).toHaveBeenCalledTimes(2);
    expect(screen.getByRole('alert')).toBe(alert);

    resolve(jsonResponse([{ id: 'unexpected' }]));
    await advance(10);

    expect(button).toHaveAccessibleName('Tentar novamente');
    expect(button).toHaveFocus();
    // The same message in a new alert, which is what screen readers announce.
    expect(screen.getByRole('alert')).not.toBe(alert);
    expect(screen.getByRole('alert')).toHaveTextContent(
      'A API devolveu uma resposta inesperada.',
    );
  });

  describe('focus after the first load fails', () => {
    const heading = () => screen.getByRole('heading', { name: 'Pedidos' });
    const retryButton = () =>
      screen.getByRole('button', { name: 'Tentar novamente' });

    beforeEach(async () => {
      fetchMock.mockImplementation(() =>
        Promise.resolve(jsonResponse([{ id: 'unexpected' }])),
      );
      await renderView();
      retryButton().focus();
    });

    it('goes to the heading when the retry works', async () => {
      answerWith(buildOrder());
      fireEvent.click(retryButton());
      await advance(10);

      expect(screen.getByRole('table')).toBeInTheDocument();
      expect(heading()).toHaveFocus();
    });

    it('stays where the user moved it during the retry', async () => {
      const { promise, resolve } = Promise.withResolvers<Response>();
      fetchMock.mockReturnValue(promise);
      fireEvent.click(retryButton());
      await advance(10);
      const other = screen.getByRole('button', { name: 'Novo pedido' });
      other.focus();
      resolve(jsonResponse([buildOrder()]));
      await advance(10);

      expect(screen.getByRole('table')).toBeInTheDocument();
      expect(other).toHaveFocus();
    });

    it('is not moved by an automatic recovery, even after a failed retry', async () => {
      fireEvent.click(retryButton());
      await advance(10);
      answerWith(buildOrder());
      await advance(10_000);

      expect(screen.getByRole('table')).toBeInTheDocument();
      expect(heading()).not.toHaveFocus();
    });
  });

  it('stays silent when it fails again by itself', async () => {
    fetchMock.mockImplementation(() =>
      Promise.resolve(jsonResponse([{ id: 'unexpected' }])),
    );
    await renderView();
    const alert = screen.getByRole('alert');
    const changes: MutationRecord[] = [];
    new MutationObserver((records) => changes.push(...records)).observe(
      document.body,
      {
        subtree: true,
        childList: true,
        characterData: true,
        attributes: true,
      },
    );

    await advance(20_000);

    expect(fetchMock).toHaveBeenCalledTimes(3);
    expect(screen.getByRole('alert')).toBe(alert);
    expect(changes).toEqual([]);
  });

  it('cancels the request when the page is left', () => {
    fetchMock.mockReturnValue(new Promise(() => {}));
    const { unmount } = renderWithQuery(<OrdersView />);
    unmount();

    expect(fetchMock.mock.calls[0]?.[1]?.signal?.aborted).toBe(true);
  });

  it('keeps the error on the screen while it tries again by itself', async () => {
    fetchMock.mockResolvedValue(jsonResponse([{ id: 'unexpected' }]));
    await renderView();
    expect(screen.getByRole('alert')).toHaveTextContent(
      'A API devolveu uma resposta inesperada.',
    );

    fetchMock.mockReturnValue(new Promise(() => {}));
    await advance(10_000);

    expect(fetchMock).toHaveBeenCalledTimes(2);
    expect(screen.getByRole('alert')).toBeInTheDocument();
    expect(screen.queryByText('Carregando pedidos…')).not.toBeInTheDocument();
  });

  it('keeps the data and warns when an update fails, and then recovers', async () => {
    answerWith(buildOrder());
    await renderView();
    const indicator = screen.getByRole('status', { name: 'Atualização' });
    expect(indicator).toHaveTextContent('Atualização automática ativa.');

    fetchMock.mockRejectedValue(networkFailure());
    await advance(2_000);

    expect(fetchMock).toHaveBeenCalledTimes(2);
    expect(screen.getByRole('table')).toBeInTheDocument();
    expect(indicator).toHaveTextContent('podem estar desatualizados');
    expect(indicator).not.toHaveTextContent('ativa');

    answerWith(buildOrder());
    await advance(2_000);

    expect(indicator).toHaveTextContent('Atualização automática ativa.');
  });
});

describe('polling', () => {
  it('slows down when every order is completed', async () => {
    answerWith(buildOrder({ status: 'Processing' }));
    await renderView();
    answerWith(buildOrder({ status: 'Completed' }));
    await advance(2_000);
    expect(fetchMock).toHaveBeenCalledTimes(2);

    await advance(9_000);
    expect(fetchMock).toHaveBeenCalledTimes(2);

    await advance(1_000);
    expect(fetchMock).toHaveBeenCalledTimes(3);
  });

  it('stops in the background and updates at once when the tab is back', async () => {
    const visibility = vi.spyOn(document, 'visibilityState', 'get');
    answerWith(buildOrder());
    await renderView();

    visibility.mockReturnValue('hidden');
    fireEvent(window, new Event('visibilitychange'));
    await advance(30_000);
    expect(fetchMock).toHaveBeenCalledTimes(1);

    visibility.mockReturnValue('visible');
    fireEvent(window, new Event('visibilitychange'));
    await advance(0);
    expect(fetchMock).toHaveBeenCalledTimes(2);
  });
});

describe('status changes', () => {
  it('announces and highlights only what changed after the first load', async () => {
    const other = buildOrder({ id: OTHER_ORDER_ID, customer: 'João Souza' });
    answerWith(buildOrder(), other);
    renderWithQuery(<OrdersView />);
    // Already there, before any message.
    const region = announcer();
    await advance(10);
    expect(region).toBeEmptyDOMElement();
    expect(rowOf('Maria Silva')).not.toHaveAttribute('data-highlight');

    answerWith(buildOrder({ status: 'Processing' }), other);
    await advance(2_000);

    expect(announcer()).toBe(region);
    expect(region).toHaveTextContent('Pedido de Maria Silva: Processando');
    expect(rowOf('Maria Silva')).toHaveAttribute('data-highlight', 'even');
    expect(rowOf('João Souza')).not.toHaveAttribute('data-highlight');

    // An update with no change adds nothing for the screen reader to read.
    const message = region.firstChild;
    await advance(2_000);
    expect(region.firstChild).toBe(message);

    answerWith(buildOrder({ status: 'Completed' }), other);
    await advance(2_000);
    expect(region).toHaveTextContent('Pedido de Maria Silva: Finalizado');
    // The other animation, so that the highlight starts again.
    expect(rowOf('Maria Silva')).toHaveAttribute('data-highlight', 'odd');
  });

  it('does not cut a highlight short when another order changes right after', async () => {
    const other = { id: OTHER_ORDER_ID, customer: 'João Souza' };
    answerWith(buildOrder(), buildOrder(other));
    await renderView();
    answerWith(buildOrder({ status: 'Processing' }), buildOrder(other));
    await advance(2_000);
    answerWith(
      buildOrder({ status: 'Processing' }),
      buildOrder({ ...other, status: 'Processing' }),
    );
    await advance(2_000);

    // The same value, so the animation goes on instead of starting again.
    expect(rowOf('Maria Silva')).toHaveAttribute('data-highlight', 'even');
    expect(rowOf('João Souza')).toHaveAttribute('data-highlight', 'even');
    expect(announcer()).toHaveTextContent('Pedido de João Souza: Processando');
  });

  it('keeps the announcements available while the form is open', async () => {
    answerWith(buildOrder());
    await renderView();
    fireEvent.click(screen.getByRole('button', { name: 'Novo pedido' }));
    // The dialog hides the rest of the page from screen readers, except the live regions.
    expect(screen.queryByRole('table')).not.toBeInTheDocument();

    answerWith(buildOrder({ status: 'Processing' }));
    await advance(2_000);

    expect(announcer()).toHaveTextContent('Pedido de Maria Silva: Processando');
    expect(
      screen.getByRole('status', { name: 'Criação de pedido' }),
    ).toBeEmptyDOMElement();
  });

  it('gathers the changes of one update, and repeats an equal message', async () => {
    const both = (status: 'Pending' | 'Processing' | 'Completed') => [
      buildOrder({ status }),
      buildOrder({ status, id: OTHER_ORDER_ID }),
    ];
    answerWith(...both('Pending'));
    await renderView();

    answerWith(...both('Processing'));
    await advance(2_000);
    expect(announcer()).toHaveTextContent(/^2 pedidos mudaram de status$/);
    const message = announcer().firstChild;

    answerWith(...both('Completed'));
    await advance(2_000);
    expect(announcer()).toHaveTextContent(/^2 pedidos mudaram de status$/);
    expect(announcer().firstChild).not.toBe(message);
  });
});
