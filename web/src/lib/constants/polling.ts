/** While some order on the screen can still change. Processing lasts 5 seconds, so it is always seen. */
export const ACTIVE_POLLING_MS = 2_000;

/** When nothing is in progress, or when the first load failed. */
export const IDLE_POLLING_MS = 10_000;

/**
 * With a real-time connection. It does not prove that the messages are arriving: the API stays connected
 * to the browser even when it cannot receive them from the broker.
 */
export const CHECK_POLLING_MS = 30_000;
