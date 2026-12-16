import {
  HttpTransportType,
  HubConnectionBuilder,
  LogLevel,
} from '@microsoft/signalr';

import { env } from '@/lib/env';

const HUB_PATH = '/hubs/orders';
const MESSAGE = 'OrderStatusChanged';

/** Without any message or ping from the API for this long, the connection is considered lost. */
const SERVER_TIMEOUT_MS = 15_000;

const RETRY_DELAYS_MS = [0, 2_000, 5_000];
const MAX_RETRY_DELAY_MS = 10_000;

/**
 * Only a connection that lasted this long starts the delays again when it is lost. Otherwise, a hub that
 * accepts and closes at once would cause attempts, and readings of the data, without any pause.
 */
const STABLE_CONNECTION_MS = 10_000;

/** `connecting` is only the first attempt; from then on, it is either connected or not. */
export type RealtimeStatus = 'connecting' | 'connected' | 'disconnected';

interface ConnectionHandlers {
  onStatusChange: (status: Exclude<RealtimeStatus, 'connecting'>) => void;
  onMessage: (message: unknown) => void;
}

/**
 * Keeps a connection to the hub open until the returned function is called. The automatic reconnection of
 * SignalR does not cover the first attempt, so every attempt goes through the same cycle here.
 */
export function openConnection({
  onStatusChange,
  onMessage,
}: ConnectionHandlers): () => void {
  const hub = new HubConnectionBuilder()
    .withUrl(`${env.apiUrl}${HUB_PATH}`, {
      transport: HttpTransportType.WebSockets,
      skipNegotiation: true,
    })
    // Failures are expected and shown on the screen.
    .configureLogging(LogLevel.None)
    .build();
  hub.serverTimeoutInMilliseconds = SERVER_TIMEOUT_MS;

  let closed = false;
  let attempts = 0;
  let connectedAt = 0;
  let timer: ReturnType<typeof setTimeout>;

  function scheduleAttempt() {
    // Even the immediate attempt waits for a timer: in development, React mounts everything twice, and
    // the first mount is undone before it opens a socket.
    timer = setTimeout(
      () => void connect(),
      RETRY_DELAYS_MS[attempts] ?? MAX_RETRY_DELAY_MS,
    );
    attempts++;
  }

  async function connect() {
    try {
      await hub.start();
    } catch {
      retry();
      return;
    }

    if (!closed) {
      connectedAt = performance.now();
      onStatusChange('connected');
    }
  }

  function handleLoss() {
    if (performance.now() - connectedAt >= STABLE_CONNECTION_MS) {
      attempts = 0;
    }
    retry();
  }

  function retry() {
    if (!closed) {
      onStatusChange('disconnected');
      scheduleAttempt();
    }
  }

  hub.on(MESSAGE, (message: unknown) => {
    if (!closed) {
      onMessage(message);
    }
  });
  hub.onclose(handleLoss);
  scheduleAttempt();

  return () => {
    closed = true;
    clearTimeout(timer);
    // Also ends an attempt in progress, as soon as its socket opens or fails.
    hub.stop().catch(() => {});
  };
}
