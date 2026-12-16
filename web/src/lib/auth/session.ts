import { useSyncExternalStore } from 'react';
import { z } from 'zod';

import { ApiError } from '@/lib/http/api-error';
import { jsonPost, request } from '@/lib/http/request';

/** The tabs share the cookie, which changes at each renewal, so they take turns to use it. */
const LOCK = 'orderflow-session';

/** Tells the other tabs that the user left. Carries no data. */
const LEFT_CHANNEL = 'orderflow-left';

/** How long to wait for the cookie that another renewal has just changed. */
const CONFLICT_DELAY_MS = 1_000;

/** A token this close to its end is renewed before opening a connection. */
const EXPIRATION_MARGIN_MS = 30_000;

const sessionSchema = z.object({
  accessToken: z.string().min(1),
  expiresIn: z.number().positive(),
  user: z.object({ name: z.string() }),
});

type EndReason =
  /** There was no session when the page was loaded. */
  'absent' | 'expired' | 'left';

export type Session =
  | { status: 'restoring' }
  | { status: 'unreachable'; error: unknown }
  | { status: 'active'; userName: string }
  | { status: 'ended'; reason: EndReason };

const RESTORING: Session = { status: 'restoring' };

// Only in memory, where other pages and the browser storage have no copy of it. On the server, it never changes.
let session: Session = RESTORING;
let access: { token: string; expiresAt: number } | null = null;
let renewal: Promise<string> | null = null;
/** Open while there is a session, whatever the page on the screen. */
let otherTabs: BroadcastChannel | null = null;
const listeners = new Set<() => void>();

export function useSession(): Session {
  return useSyncExternalStore(
    subscribe,
    () => session,
    () => RESTORING,
  );
}

export function getAccessToken(): string | null {
  return access?.token ?? null;
}

/** For what cannot tell why it was refused, such as a connection to the hub. */
export function getFreshAccessToken(): Promise<string> {
  return access && access.expiresAt - Date.now() > EXPIRATION_MARGIN_MS
    ? Promise.resolve(access.token)
    : renew();
}

/** Gets a token after that one was refused. Whoever comes late uses the one that another call already got. */
export function renewAfter(refused: string | null): Promise<string> {
  return access && access.token !== refused
    ? Promise.resolve(access.token)
    : renew();
}

/** Recovers the session of the cookie when the page is loaded. The result is in the session itself. */
export async function restoreSession(): Promise<void> {
  try {
    await renew();
  } catch (error) {
    if (session.status !== 'ended') {
      change({ status: 'unreachable', error });
    }
  }
}

export function enter(
  path: '/auth/login' | '/auth/register',
  credentials: object,
): Promise<void> {
  return inTurn(async () => {
    activate(
      await request(
        path,
        { ...jsonPost(credentials), credentials: 'include' },
        { schema: sessionSchema },
      ),
    );
  });
}

/** If the API does not answer, the session goes on: otherwise, the cookie would still be valid in the browser. */
export async function leave(): Promise<void> {
  await inTurn(() =>
    request(
      '/auth/logout',
      { method: 'POST', credentials: 'include' },
      { schema: z.undefined() },
    ),
  );
  otherTabs?.postMessage(null);
  endSession('left');
}

/** The first reason is the one that counts. */
export function endSession(reason: EndReason) {
  if (session.status !== 'ended') {
    access = null;
    otherTabs?.close();
    otherTabs = null;
    change({ status: 'ended', reason });
  }
}

/** Calls at the same time share the same renewal. */
function renew(): Promise<string> {
  renewal ??= inTurn(requestRenewal).finally(() => {
    renewal = null;
  });

  return renewal;
}

async function requestRenewal(): Promise<string> {
  refuseIfEnded();
  try {
    const renewed = await refresh();
    // The user may have left in another tab in the meantime.
    refuseIfEnded();

    return activate(renewed);
  } catch (error) {
    // Any other failure says nothing about the session, which goes on.
    if (
      hasCode(error, 'session_expired') ||
      hasCode(error, 'refresh_conflict')
    ) {
      endSession(session.status === 'active' ? 'expired' : 'absent');
    }
    throw error;
  }
}

async function refresh() {
  try {
    return await sendRefresh();
  } catch (error) {
    if (!hasCode(error, 'refresh_conflict')) {
      throw error;
    }
  }

  await new Promise((resolve) => setTimeout(resolve, CONFLICT_DELAY_MS));

  return sendRefresh();
}

function sendRefresh() {
  return request(
    '/auth/refresh',
    // Even if the page is closed or reloaded, the request ends and the browser keeps the new cookie.
    { method: 'POST', credentials: 'include', keepalive: true },
    { schema: sessionSchema },
  );
}

function activate({
  accessToken,
  expiresIn,
  user,
}: z.infer<typeof sessionSchema>) {
  access = { token: accessToken, expiresAt: Date.now() + expiresIn * 1_000 };
  if (!otherTabs) {
    otherTabs = new BroadcastChannel(LEFT_CHANNEL);
    otherTabs.onmessage = () => endSession('left');
  }
  if (session.status !== 'active' || session.userName !== user.name) {
    change({ status: 'active', userName: user.name });
  }

  return accessToken;
}

function refuseIfEnded() {
  if (session.status === 'ended') {
    throw new ApiError({ status: 401, code: 'session_expired' });
  }
}

function hasCode(error: unknown, code: string) {
  return error instanceof ApiError && error.code === code;
}

function inTurn<T>(task: () => Promise<T>): Promise<T> {
  // Not every browser has it. Without it, the API still refuses the second of two renewals.
  return 'locks' in navigator ? navigator.locks.request(LOCK, task) : task();
}

function change(next: Session) {
  session = next;
  listeners.forEach((listener) => listener());
}

function subscribe(listener: () => void) {
  listeners.add(listener);

  return () => {
    listeners.delete(listener);
  };
}
