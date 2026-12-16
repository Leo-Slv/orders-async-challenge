import { act, render, screen } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { jsonResponse, networkFailure, stubFetch } from '@/test/http';
import { type FakeHub, hubs } from '@/test/hub';
import { buildOrder, buildOrderDetails, ORDER_ID } from '@/test/orders';
import { createWrapper } from '@/test/render';

import { OrderView } from '../components/order-view';
import { OrdersView } from '../components/orders-view';
import { OrdersRealtimeProvider } from './realtime-provider';

vi.mock('@microsoft/signalr', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@microsoft/signalr')>()),
  HubConnectionBuilder: (await import('@/test/hub')).FakeHubBuilder,
}));

const ACTIVE = 'Atualização em tempo real ativa.';
const CONNECTING = 'Atualização automática ativa.';
const UNAVAILABLE =
  'Tempo real indisponível. Os dados são consultados periodicamente.';

let fetchMock: ReturnType<typeof stubFetch>;

beforeEach(() => {
  vi.useFakeTimers();
  fetchMock = stubFetch();
  hubs.length = 0;
});

afterEach(() => {
  vi.useRealTimers();
});

const advance = (ms: number) => act(() => vi.advanceTimersByTimeAsync(ms));
const started = () => hubs.filter((hub) => hub.starts > 0);

function answerWith(body: unknown) {
  fetchMock.mockImplementation(() => Promise.resolve(jsonResponse(body)));
}

async function change(action: (hub: FakeHub) => void) {
  const hub = hubs.at(-1);
  if (!hub) {
    throw new Error('There is no connection.');
  }
  act(() => action(hub));
  await advance(10);
}

async function renderView(view = <OrdersView />) {
  const result = render(
    <OrdersRealtimeProvider>{view}</OrdersRealtimeProvider>,
    { wrapper: createWrapper() },
  );
  await advance(10);

  return result;
}

const indicator = () => screen.getByRole('status', { name: 'Atualização' });

describe('lifecycle', () => {
  it('keeps the same connection when the page changes, and closes it at the end', async () => {
    answerWith([buildOrder()]);
    const { rerender, unmount } = await renderView();
    await change((hub) => hub.accept());

    answerWith(buildOrderDetails());
    rerender(
      <OrdersRealtimeProvider>
        <OrderView id={ORDER_ID} />
      </OrdersRealtimeProvider>,
    );
    await advance(10);
    expect(indicator()).toHaveTextContent(ACTIVE);
    expect(hubs).toHaveLength(1);
    expect(hubs[0]?.starts).toBe(1);

    unmount();
    expect(hubs[0]?.connected).toBe(false);
    await advance(60_000);
    expect(hubs[0]?.starts).toBe(1);
  });

  it('opens a single connection when React mounts twice', async () => {
    answerWith([buildOrder()]);
    render(
      <OrdersRealtimeProvider>
        <OrdersView />
      </OrdersRealtimeProvider>,
      { wrapper: createWrapper(), reactStrictMode: true },
    );
    await advance(10);

    expect(hubs).toHaveLength(2);
    expect(hubs[0]?.stops).toBe(1);
    expect(started()).toEqual([hubs[1]]);
  });
});

describe('indicator', () => {
  it('tells the mode, always in the same region', async () => {
    answerWith([buildOrder()]);
    await renderView();
    const region = indicator();
    expect(region).toHaveAttribute('aria-live', 'polite');
    expect(region).toHaveTextContent(CONNECTING);

    await change((hub) => hub.refuse());
    expect(region).toHaveTextContent(UNAVAILABLE);

    await advance(2_000);
    // The next attempts do not go back to the text of the first one.
    expect(region).toHaveTextContent(UNAVAILABLE);
    await change((hub) => hub.accept());
    expect(region).toHaveTextContent(ACTIVE);

    await change((hub) => hub.drop());
    expect(region).toHaveTextContent(UNAVAILABLE);
    expect(indicator()).toBe(region);
  });

  it('gives priority to a failed update', async () => {
    answerWith([buildOrder()]);
    await renderView();
    await change((hub) => hub.accept());
    fetchMock.mockRejectedValue(networkFailure());
    await change((hub) => hub.receive({ orderId: ORDER_ID, version: 2 }));

    expect(indicator()).toHaveTextContent('podem estar desatualizados');
    expect(indicator()).not.toHaveTextContent('tempo real');
  });

  it('keeps the text of a completed order in any mode', async () => {
    answerWith(buildOrderDetails({ status: 'Completed' }));
    await renderView(<OrderView id={ORDER_ID} />);
    await change((hub) => hub.accept());
    await change((hub) => hub.drop());

    expect(
      screen.getByText(/Pedido finalizado, sem novas atualizações\./),
    ).toBeInTheDocument();
    expect(indicator()).toBeEmptyDOMElement();
    await advance(120_000);
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });
});

describe('updates', () => {
  it('does not wait for the connection to load the data', async () => {
    answerWith([buildOrder()]);
    await renderView();

    expect(hubs[0]?.connected).toBe(false);
    expect(screen.getByRole('table')).toBeInTheDocument();
  });

  it('follows the order by the messages, with only a check every 30 seconds', async () => {
    answerWith(buildOrderDetails());
    await renderView(<OrderView id={ORDER_ID} />);
    await change((hub) => hub.accept());
    // The load and the connection.
    expect(fetchMock).toHaveBeenCalledTimes(2);

    await advance(29_000);
    expect(fetchMock).toHaveBeenCalledTimes(2);
    await advance(1_000);
    expect(fetchMock).toHaveBeenCalledTimes(3);

    answerWith(buildOrderDetails({ status: 'Processing' }));
    await change((hub) => hub.receive({ orderId: ORDER_ID, version: 2 }));
    await change((hub) => hub.receive({ orderId: ORDER_ID, version: 2 }));
    expect(fetchMock).toHaveBeenCalledTimes(4);
    const changes = screen.getByRole('status', { name: 'Mudanças de status' });
    expect(changes).toHaveTextContent('Pedido de Maria Silva: Processando');

    answerWith(buildOrderDetails({ status: 'Completed' }));
    await change((hub) => hub.receive({ orderId: ORDER_ID, version: 3 }));
    expect(changes).toHaveTextContent('Pedido de Maria Silva: Finalizado');
    expect(fetchMock).toHaveBeenCalledTimes(5);
  });

  it('polls while there is no connection, and stops when it is back', async () => {
    answerWith([buildOrder()]);
    await renderView();
    await change((hub) => hub.accept());
    // A stable connection, whose loss is followed by an immediate attempt.
    await advance(10_000);
    await change((hub) => hub.drop());
    const beforePolling = fetchMock.mock.calls.length;

    await change((hub) => hub.refuse());
    // Counted from the refusal: until then, another connection could still take its place unnoticed.
    await advance(2_000);
    expect(fetchMock).toHaveBeenCalledTimes(beforePolling + 1);

    // The second attempt, 2 seconds after the first one failed.
    await advance(50);
    // Read at once, without waiting for the next polling cycle.
    const beforeConnecting = fetchMock.mock.calls.length;
    await change((hub) => hub.accept());
    expect(fetchMock).toHaveBeenCalledTimes(beforeConnecting + 1);

    await advance(29_000);
    expect(fetchMock).toHaveBeenCalledTimes(beforeConnecting + 1);
  });

  it('polls after a failed update even when connected, until one works', async () => {
    answerWith([buildOrder()]);
    await renderView();
    await change((hub) => hub.accept());
    fetchMock.mockRejectedValue(networkFailure());
    await change((hub) => hub.receive({ orderId: ORDER_ID, version: 2 }));
    const failed = fetchMock.mock.calls.length;

    answerWith([buildOrder({ status: 'Processing' })]);
    await advance(2_000);
    expect(fetchMock).toHaveBeenCalledTimes(failed + 1);
    expect(indicator()).toHaveTextContent(ACTIVE);

    await advance(28_000);
    expect(fetchMock).toHaveBeenCalledTimes(failed + 1);
  });
});
