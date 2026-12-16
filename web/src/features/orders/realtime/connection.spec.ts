import { HttpTransportType, LogLevel } from '@microsoft/signalr';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { getFreshAccessToken } from '@/lib/auth/session';
import { type FakeHub, hubs } from '@/test/hub';

import { openConnection } from './connection';

vi.mock('@microsoft/signalr', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@microsoft/signalr')>()),
  HubConnectionBuilder: (await import('@/test/hub')).FakeHubBuilder,
}));

const onStatusChange = vi.fn();
const onMessage = vi.fn();
let close: () => void;
let hub: FakeHub;

const advance = (ms: number) => vi.advanceTimersByTimeAsync(ms);
const statuses = () => onStatusChange.mock.calls.map(([status]) => status);

beforeEach(() => {
  vi.useFakeTimers();
  onStatusChange.mockReset();
  onMessage.mockReset();
  hubs.length = 0;
  close = openConnection({ onStatusChange, onMessage });
  hub = hubs[0]!;
});

afterEach(() => {
  close();
  vi.useRealTimers();
});

/** Each attempt must start exactly after its delay, not before. */
async function expectAttemptAfter(delay: number) {
  const before = hub.starts;
  if (delay > 0) {
    await advance(delay - 1);
    expect(hub.starts).toBe(before);
  }
  await advance(delay > 0 ? 1 : 0);
  expect(hub.starts).toBe(before + 1);
}

async function refuse() {
  hub.refuse();
  // Only the promises, without moving the clock.
  await advance(0);
}

async function accept() {
  hub.accept();
  await advance(0);
}

it('uses only WebSocket, without negotiation or logs, at the address of the API', () => {
  expect(hub.settings).toEqual({
    url: 'http://localhost:8080/hubs/orders',
    options: {
      transport: HttpTransportType.WebSockets,
      skipNegotiation: true,
      accessTokenFactory: getFreshAccessToken,
    },
    logLevel: LogLevel.None,
  });
  expect(hub.serverTimeoutInMilliseconds).toBe(15_000);
});

describe('attempts', () => {
  it('insists on the first connection, without limit', async () => {
    await expectAttemptAfter(0);
    expect(statuses()).toEqual([]);

    for (const delay of [2_000, 5_000, 10_000, 10_000, 10_000]) {
      await refuse();
      await expectAttemptAfter(delay);
    }
    await accept();

    expect(statuses().at(0)).toBe('disconnected');
    expect(statuses().at(-1)).toBe('connected');
    expect(hubs).toHaveLength(1);
  });

  it('starts the cycle again, at once, each time a stable connection is lost', async () => {
    await expectAttemptAfter(0);
    await accept();

    for (let time = 0; time < 2; time++) {
      await advance(10_000);
      onStatusChange.mockReset();
      hub.drop();
      await expectAttemptAfter(0);
      expect(statuses()).toEqual([]);
      await refuse();
      expect(statuses()).toEqual(['disconnected']);
      await expectAttemptAfter(2_000);
      await accept();
      expect(statuses().at(-1)).toBe('connected');
    }
  });

  it('replaces a stable connection in up to 2 seconds without reporting a loss', async () => {
    await expectAttemptAfter(0);
    await accept();
    await advance(10_000);
    onStatusChange.mockReset();

    hub.drop();
    await expectAttemptAfter(0);
    await advance(1_999);
    expect(statuses()).toEqual([]);
    await accept();
    await advance(60_000);

    // Reported again, because what was sent in between is lost and has to be read.
    expect(statuses()).toEqual(['connected']);
  });

  it('reports the loss when the new connection takes more than 2 seconds', async () => {
    await expectAttemptAfter(0);
    await accept();
    await advance(10_000);
    onStatusChange.mockReset();

    hub.drop();
    await advance(2_000);
    expect(statuses()).toEqual(['disconnected']);
    await accept();
    expect(statuses()).toEqual(['disconnected', 'connected']);
  });

  it('forgets the wait for a new connection when it is closed', async () => {
    await expectAttemptAfter(0);
    await accept();
    await advance(10_000);
    onStatusChange.mockReset();

    hub.drop();
    close();
    await advance(60_000);

    expect(statuses()).toEqual([]);
    expect(vi.getTimerCount()).toBe(0);
  });

  it('keeps the delays growing while the connections are short', async () => {
    await expectAttemptAfter(0);
    for (const delay of [2_000, 5_000, 10_000, 10_000]) {
      await accept();
      hub.drop();
      await expectAttemptAfter(delay);
    }

    // One millisecond less than a stable connection.
    await accept();
    await advance(9_999);
    hub.drop();
    await expectAttemptAfter(10_000);

    await accept();
    await advance(10_000);
    hub.drop();
    await expectAttemptAfter(0);
  });

  it('never has two attempts at the same time, nor new ones while connected', async () => {
    await expectAttemptAfter(0);
    await advance(60_000);
    expect(hub.starts).toBe(1);

    await accept();
    await advance(60_000);
    expect(hub.starts).toBe(1);
  });
});

describe('closing', () => {
  it('opens nothing when it comes before the first attempt', async () => {
    close();
    await advance(60_000);

    expect(hub.starts).toBe(0);
  });

  it('ends an attempt in progress, without another one', async () => {
    await expectAttemptAfter(0);
    close();
    await advance(60_000);

    expect(hub.stops).toBe(1);
    expect(hub.starts).toBe(1);
    expect(onStatusChange).not.toHaveBeenCalled();
  });

  it('ignores an attempt that works too late', async () => {
    await expectAttemptAfter(0);
    hub.accept();
    close();
    await advance(60_000);

    expect(hub.connected).toBe(false);
    expect(hub.starts).toBe(1);
    expect(onStatusChange).not.toHaveBeenCalled();
  });

  it('cancels the wait for the next attempt', async () => {
    await expectAttemptAfter(0);
    await refuse();
    close();
    await advance(60_000);

    expect(hub.starts).toBe(1);
  });

  it('cancels the wait that follows a short connection', async () => {
    await expectAttemptAfter(0);
    await accept();
    hub.drop();
    close();
    await advance(60_000);

    expect(hub.starts).toBe(1);
    expect(vi.getTimerCount()).toBe(0);
  });

  it('ends the open connection, which is not a loss', async () => {
    await expectAttemptAfter(0);
    await accept();
    close();
    hub.receive({});
    await advance(60_000);

    expect(hub.connected).toBe(false);
    expect(hub.starts).toBe(1);
    expect(statuses()).toEqual(['connected']);
    expect(onMessage).not.toHaveBeenCalled();
  });
});

it('delivers only the message of the contract', async () => {
  await expectAttemptAfter(0);
  await accept();
  hub.receive({ orderId: 'a' });
  hub.receive({ orderId: 'b' }, 'Other');

  expect(onMessage.mock.calls).toEqual([[{ orderId: 'a' }]]);
});
